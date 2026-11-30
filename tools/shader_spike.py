#!/usr/bin/env python3
"""Feasibility spike: extract Unity 2018.4 D3D11 (DXBC) shader subprograms from a
maimai DX install and try DXBC -> SPIR-V -> GLSL ES 3.00.

Read-only with respect to the game. All output goes under --out.

Usage:
  uv run --with UnityPy --with lz4 python shader_spike.py \
      --package "D:/.../Package/Sinmai_Data" --out "D:/.../work/shaders" \
      --tools "D:/.../work/tools"
"""
import argparse, json, os, re, struct, subprocess, sys

import UnityPy

FILES = [
    "globalgamemanagers.assets", "resources.assets", "sharedassets0.assets",
    "level0", "globalgamemanagers",
    "Resources/unity_builtin_extra", "Resources/unity default resources",
]
STAGE_ATTRS = [("progVertex", "vert"), ("progFragment", "frag"),
               ("progGeometry", "geom"), ("progHull", "hull"), ("progDomain", "dom")]


def safe(name):
    return re.sub(r"[^A-Za-z0-9._-]+", "_", name).strip("_") or "shader"


def extract_d3d11(data):
    """Return (shader_name, [(blob_index, stage, dxbc_bytes)])."""
    plats = [getattr(p, "value", p) for p in data.platforms]
    pf = getattr(data, "m_ParsedForm", None)
    name = pf.m_Name if pf else ""
    if 4 not in plats:
        return name, []
    i = plats.index(4)
    blob = bytes(data.compressedBlob)
    off, clen, dlen = data.offsets[i], data.compressedLengths[i], data.decompressedLengths[i]

    import lz4.block
    decomp = lz4.block.decompress(blob[off:off + clen], uncompressed_size=dlen)

    # blob index -> stage(s), read from the serialized passes
    stages = {}
    if pf:
        for sub in pf.m_SubShaders:
            for p in sub.m_Passes:
                for attr, stage in STAGE_ATTRS:
                    prog = getattr(p, attr, None)
                    for sp in (getattr(prog, "m_SubPrograms", None) or []):
                        stages.setdefault(sp.m_BlobIndex, set()).add(stage)

    n = struct.unpack_from("<I", decomp, 0)[0]
    out = []
    for s in range(n):
        e_off, e_len = struct.unpack_from("<II", decomp, 4 + s * 8)
        s_data = decomp[e_off:e_off + e_len]
        pos = s_data.find(b"DXBC")
        if pos < 0:
            continue
        size = struct.unpack_from("<I", s_data, pos + 24)[0]
        st = stages.get(s)
        stage = "+".join(sorted(st)) if st else "other"
        out.append((s, stage, s_data[pos:pos + size]))
    return name, out


def run(cmd):
    p = subprocess.run(cmd, capture_output=True, text=True)
    msg = (p.stderr or p.stdout or "").strip().splitlines()
    return p.returncode, msg[0] if msg else ""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--package", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--tools", required=True)
    a = ap.parse_args()

    dxbc_dir = os.path.join(a.out, "dxbc")
    spv_dir = os.path.join(a.out, "spv")
    glsl_dir = os.path.join(a.out, "glsl")
    for d in (dxbc_dir, spv_dir, glsl_dir):
        os.makedirs(d, exist_ok=True)

    dxbc2spv = os.path.join(a.tools, "dxbc2spv.exe")
    spirv_cross = os.path.join(a.tools, "spirv-cross.exe")
    glslang = os.path.join(a.tools, "glslangValidator.exe")

    shaders, entries, read_errors = 0, [], []
    used_names = set()
    for rel in FILES:
        path = os.path.join(a.package, rel)
        if not os.path.exists(path):
            continue
        env = UnityPy.load(path)  # read-only; never env.save()
        for obj in env.objects:
            if obj.type.name != "Shader":
                continue
            try:
                data = obj.read()
            except Exception as e:  # noqa: BLE001 - report, do not guess
                read_errors.append(f"{rel}:{obj.path_id}: {e}")
                continue
            name, subs = extract_d3d11(data)
            if not subs:
                continue
            shaders += 1
            for blob_index, stage, dxbc in subs:
                base = f"{safe(name)}_{blob_index}_{stage}"
                fn = base + ".dxbc"
                n = 1
                while fn.lower() in used_names:
                    fn = f"{base}_{n}.dxbc"
                    n += 1
                used_names.add(fn.lower())
                with open(os.path.join(dxbc_dir, fn), "wb") as f:
                    f.write(dxbc)
                entries.append(dict(shader=name, file=rel, path_id=obj.path_id,
                                    blob_index=blob_index, stage=stage,
                                    dxbc=fn, size=len(dxbc)))

    # ---- conversion ----
    for e in entries:
        dxbc = os.path.join(dxbc_dir, e["dxbc"])
        stem = os.path.splitext(e["dxbc"])[0]
        spv = os.path.join(spv_dir, stem + ".spv")
        glsl = os.path.join(glsl_dir, stem + ".glsl")
        e["dxbc_to_spirv"] = "skip" if not os.path.exists(dxbc2spv) else None
        e["spirv_to_glsl"] = "skip" if not os.path.exists(spirv_cross) else None
        e["glslang"] = "skip" if not os.path.exists(glslang) else None

        if os.path.exists(dxbc2spv):
            rc, msg = run([dxbc2spv, dxbc, spv])
            e["dxbc_to_spirv"] = "ok" if rc == 0 and os.path.exists(spv) else "fail"
            e["dxbc_error"] = "" if rc == 0 else msg
        if e["dxbc_to_spirv"] == "ok" and os.path.exists(spirv_cross):
            rc, msg = run([spirv_cross, spv, "--es", "--version", "300",
                           "--output", glsl])
            e["spirv_to_glsl"] = "ok" if rc == 0 and os.path.exists(glsl) else "fail"
            e["glsl_error"] = "" if rc == 0 else msg
        if e["spirv_to_glsl"] == "ok" and os.path.exists(glslang):
            # a blob index can be listed for more than one stage; try each and
            # keep the first that validates (a DXBC blob is only one stage)
            lmap = {"vert": "vert", "frag": "frag", "geom": "geom",
                    "hull": "tesc", "dom": "tese"}
            langs = [lmap.get(s) for s in e["stage"].split("+")]
            for lang in [l for l in langs if l]:
                rc, msg = run([glslang, "-S", lang, glsl])
                if rc == 0:
                    e["glslang"] = "ok"
                    e["glslang_error"] = ""
                    e["glslang_stage"] = lang
                    break
            else:
                if any(langs):
                    e["glslang"] = "fail"
                    e["glslang_error"] = msg
                else:
                    e["glslang"] = "n/a"

    summary = dict(shaders=shaders, subprograms=len(entries),
                   read_errors=read_errors,
                   stages={s: sum(1 for e in entries if e["stage"] == s)
                           for s in sorted({e["stage"] for e in entries})})
    with open(os.path.join(a.out, "results.json"), "w", encoding="utf-8") as f:
        json.dump(dict(summary=summary, entries=entries), f, indent=1)
    print(json.dumps(summary, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
