"""Copy the game's main Unity data files and retarget the copies from StandaloneWindows64 to Android.

usage: uv run --with UnityPy python tools/retarget_data.py <Package dir> <out Data dir>
Reads <Package>/Sinmai_Data read-only. Writes only into <out Data dir>.
- every SerializedFile header: target platform 19 (StandaloneWindows64) -> 13 (Android)
- BuildSettings.m_GraphicsAPIs: [Direct3D11] -> [OpenGLES3]
Shaders still carry only D3D11 programs; GLES3 programs are injected by a later step.
"""
import pathlib, shutil, struct, sys

import UnityPy

ANDROID, WIN64 = 13, 19
GLES3 = 11
# "unity default resources" is engine-owned (built for StandaloneWindows); the APK uses the Android copy
# shipped with Unity's Android support package instead (see tools/assemble_apk.ps1).
MAIN = ["globalgamemanagers", "globalgamemanagers.assets", "level0", "resources.assets", "sharedassets0.assets",
        "Resources/unity_builtin_extra"]
RAW_COPY = ["resources.assets.resS", "sharedassets0.assets.resS", "boot.config"]


def guard(src_root: pathlib.Path, out_root: pathlib.Path):
    s, o = src_root.resolve(), out_root.resolve()
    assert s != o and s not in o.parents and o not in s.parents, "output must be outside the game folder"


def platform_offset(raw: bytes) -> int:
    # SerializedFile v17 header: 4x uint32 (big endian) + endian byte + 3 reserved, then the metadata
    # starts with the unity version C string followed by the int32 target platform.
    version = struct.unpack(">I", raw[8:12])[0]
    assert version == 17, f"unsupported SerializedFile version {version}"
    assert raw[16] == 0, "expected little-endian metadata"
    return raw.index(b"\0", 20) + 1


def retarget(src: pathlib.Path, dst: pathlib.Path) -> str:
    # Byte-patch a copy instead of re-serializing, so nothing but the intended fields changes.
    raw = bytearray(src.read_bytes())
    off = platform_offset(raw)
    assert struct.unpack_from("<i", raw, off)[0] == WIN64, f"{src.name}: unexpected target"
    struct.pack_into("<i", raw, off, ANDROID)
    note = ""
    sf = next(iter(UnityPy.load(bytes(src.read_bytes())).files.values()))
    for obj in sf.objects.values():
        if obj.type.name == "BuildSettings":
            tt = obj.read_typetree()
            before = obj.get_raw_data()
            assert tt["m_GraphicsAPIs"] == [2], f"unexpected m_GraphicsAPIs {tt['m_GraphicsAPIs']}"
            tt["m_GraphicsAPIs"] = [GLES3]
            after = obj.save_typetree(tt)  # get_raw_data() would re-read the original bytes
            assert len(after) == len(before) and after != before and raw[obj.byte_start:obj.byte_start + len(before)] == before
            raw[obj.byte_start:obj.byte_start + len(after)] = after
            note = f" BuildSettings.m_GraphicsAPIs [2] -> [{GLES3}]"
    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_bytes(raw)
    check = next(iter(UnityPy.load(str(dst)).files.values()))
    assert check.target_platform == ANDROID and len(check.objects) == len(sf.objects), f"{dst.name}: verify failed"
    if note:
        apis = [o.read_typetree()["m_GraphicsAPIs"] for o in check.objects.values() if o.type.name == "BuildSettings"]
        assert apis == [[GLES3]], f"{dst.name}: m_GraphicsAPIs not patched: {apis}"
    assert dst.stat().st_size == src.stat().st_size
    return f"{src.name}: {len(sf.objects)} objects, target {WIN64}->{ANDROID}{note}"


def main():
    pkg, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    data = pkg / "Sinmai_Data"
    guard(pkg, out)
    for rel in MAIN:
        print(retarget(data / rel, out / rel))
    for rel in RAW_COPY:
        shutil.copyfile(data / rel, out / rel)
        print(f"{rel}: copied")


if __name__ == "__main__":
    main()
