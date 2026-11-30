"""Copy the game's UnityFS asset bundles and retarget each embedded SerializedFile from
StandaloneWindows64 (19) to Android (13). Only the 4-byte target field changes; blocks are
re-compressed with LZ4HC using the original block boundaries.

usage: uv run --with lz4 python tools/retarget_bundles.py <src dir> <out dir>   (src is read-only)
       uv run --with lz4 python tools/retarget_bundles.py --selftest <one bundle>
"""
import io, lzma, os, pathlib, struct, sys
from concurrent.futures import ProcessPoolExecutor

import lz4.block

ANDROID, WIN64 = 13, 19
NODE_SERIALIZED = 4
CHUNK = 0x20000


def cstr(b: bytes, i: int):
    j = b.index(b"\0", i)
    return b[i:j], j + 1


def decompress(data: bytes, kind: int, usize: int) -> bytes:
    if kind == 0:
        return data
    if kind == 1:  # Unity LZMA: 5 props bytes (lc/lp/pb + dict size) then a raw LZMA1 stream, no size header
        props, dict_size = data[0], struct.unpack_from("<I", data, 1)[0]
        f = {"id": lzma.FILTER_LZMA1, "lc": props % 9, "lp": (props // 9) % 5, "pb": props // 45, "dict_size": dict_size}
        out = lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[f]).decompress(data[5:], max_length=usize)
        assert len(out) == usize, "LZMA size mismatch"
        return out
    if kind in (2, 3):
        return lz4.block.decompress(data, uncompressed_size=usize)
    raise ValueError(f"unsupported compression {kind}")


def retarget_bundle(raw: bytes) -> tuple[bytes, int]:
    assert raw[:8] == b"UnityFS\0", "not UnityFS"
    i = 8
    fmt = struct.unpack_from(">I", raw, i)[0]; i += 4
    assert fmt == 6, f"bundle format {fmt}"
    _, i = cstr(raw, i)
    _, i = cstr(raw, i)
    head_end_of_strings = i
    size, cinfo, uinfo, flags = struct.unpack_from(">qIII", raw, i); i += 20
    assert size == len(raw), "size mismatch"
    if flags & 0x80:  # blocks info at the end
        info_c = raw[len(raw) - cinfo:]
        data_start = i
    else:
        info_c = raw[i:i + cinfo]
        data_start = i + cinfo
    info = decompress(info_c, flags & 0x3F, uinfo)
    r = io.BytesIO(info)
    hash16 = r.read(16)
    nblocks = struct.unpack(">i", r.read(4))[0]
    blocks = [struct.unpack(">IIH", r.read(10)) for _ in range(nblocks)]
    nnodes = struct.unpack(">i", r.read(4))[0]
    nodes = []
    for _ in range(nnodes):
        off, sz, nflags = struct.unpack(">qqI", r.read(20))
        name = b""
        while (c := r.read(1)) != b"\0":
            name += c
        nodes.append((off, sz, nflags, name))

    stream = bytearray()
    p = data_start
    for usz, csz, bflags in blocks:
        stream += decompress(raw[p:p + csz], bflags & 0x3F, usz)
        p += csz

    patched = 0
    for off, sz, nflags, name in nodes:
        if not nflags & NODE_SERIALIZED:
            continue
        ver = struct.unpack_from(">I", stream, off + 8)[0]
        assert ver == 17 and stream[off + 16] == 0, f"{name}: SerializedFile v{ver}"
        t = stream.index(b"\0", off + 20) + 1
        target = struct.unpack_from("<i", stream, t)[0]
        if target == ANDROID:
            continue
        assert target == WIN64, f"{name}: target {target}"
        struct.pack_into("<i", stream, t, ANDROID)
        patched += 1

    # Re-chunk into 128 KiB LZ4HC blocks (Unity's own LZ4 bundle layout) so the player can read chunks on demand.
    out_blocks, payload = [], bytearray()
    for p in range(0, len(stream), CHUNK):
        chunk = bytes(stream[p:p + CHUNK])
        c = lz4.block.compress(chunk, mode="high_compression", compression=9, store_size=False)
        if len(c) >= len(chunk):
            out_blocks.append((len(chunk), len(chunk), 0)); payload += chunk
        else:
            out_blocks.append((len(chunk), len(c), 3)); payload += c

    w = io.BytesIO()
    w.write(hash16)
    w.write(struct.pack(">i", len(out_blocks)))
    for b in out_blocks:
        w.write(struct.pack(">IIH", *b))
    w.write(struct.pack(">i", len(nodes)))
    for off, sz, nflags, name in nodes:
        w.write(struct.pack(">qqI", off, sz, nflags) + name + b"\0")
    new_info = w.getvalue()
    new_info_c = lz4.block.compress(new_info, mode="high_compression", compression=9, store_size=False)
    new_flags = (flags & ~0x3F & ~0x80) | 3  # blocks info right after the header, LZ4HC

    head = bytearray(raw[:head_end_of_strings])
    total = len(head) + 20 + len(new_info_c) + len(payload)
    head += struct.pack(">qIII", total, len(new_info_c), len(new_info), new_flags)
    return bytes(head + new_info_c + payload), patched


def retarget_bundle_readonly(raw: bytes):
    """Independent reader used by the self-test: returns (targets of each SerializedFile, data stream)."""
    i = 12
    _, i = cstr(raw, i); _, i = cstr(raw, i)
    size, cinfo, uinfo, flags = struct.unpack_from(">qIII", raw, i); i += 20
    info_c = raw[len(raw) - cinfo:] if flags & 0x80 else raw[i:i + cinfo]
    data_start = i if flags & 0x80 else i + cinfo
    info = decompress(info_c, flags & 0x3F, uinfo)
    n = struct.unpack_from(">i", info, 16)[0]
    blocks = [struct.unpack_from(">IIH", info, 20 + 10 * k) for k in range(n)]
    q = 20 + 10 * n
    nn = struct.unpack_from(">i", info, q)[0]; q += 4
    stream, p = bytearray(), data_start
    for usz, csz, bf in blocks:
        stream += decompress(raw[p:p + csz], bf & 0x3F, usz); p += csz
    res = []
    for _ in range(nn):
        off, sz, nf = struct.unpack_from(">qqI", info, q); q += 20
        _, q = cstr(info, q)
        if nf & NODE_SERIALIZED:
            t = stream.index(b"\0", off + 20) + 1
            res.append(struct.unpack_from("<i", stream, t)[0])
    return res, bytes(stream)


def one(args):
    src, dst = args
    raw = pathlib.Path(src).read_bytes()
    out, n = retarget_bundle(raw)
    pathlib.Path(dst).parent.mkdir(parents=True, exist_ok=True)
    pathlib.Path(dst).write_bytes(out)
    return n


def selftest(path: str):
    raw = pathlib.Path(path).read_bytes()
    before, s0 = retarget_bundle_readonly(raw)
    out, n = retarget_bundle(raw)
    after, s1 = retarget_bundle_readonly(out)
    assert before and all(t == WIN64 for t in before), before
    assert after == [ANDROID] * len(before) and n == len(before), after
    diff = [k for k in range(len(s0)) if s0[k] != s1[k]]
    assert len(s0) == len(s1) and len(diff) <= 4 * n, f"{len(diff)} bytes differ"
    again, n2 = retarget_bundle(out)
    assert n2 == 0, "retarget must be idempotent"
    print(f"selftest ok: {n} serialized file(s) retargeted, {len(diff)} bytes changed, {len(raw)} -> {len(out)} bytes")


def main():
    if sys.argv[1] == "--selftest":
        return selftest(sys.argv[2])
    src, out = pathlib.Path(sys.argv[1]).resolve(), pathlib.Path(sys.argv[2]).resolve()
    assert src not in out.parents and out != src, "output must be outside the source"
    jobs = []
    for f in src.rglob("*"):
        if not f.is_file():
            continue
        if f.read_bytes()[:8] != b"UnityFS\0":
            continue  # .manifest text files are not needed at runtime
        dst = out / f.relative_to(src)
        if dst.exists() and dst.stat().st_mtime >= f.stat().st_mtime:
            continue
        jobs.append((str(f), str(dst)))
    total = 0
    with ProcessPoolExecutor() as ex:
        for k, n in enumerate(ex.map(one, jobs, chunksize=32), 1):
            total += n
            if k % 2000 == 0:
                print(f"{k}/{len(jobs)}", flush=True)
    print(f"done: {len(jobs)} bundles written, {total} serialized files retargeted -> {out}")


if __name__ == "__main__":
    main()
