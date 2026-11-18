"""Readable GLSL of a game shader, from the Vulkan programs the game ships next to DX11 ones.

AssetRipper's free export leaves shaders as dummies. Every PEAK shader carries SMOL-V compressed SPIR-V (platform 18);
this decodes it (work/shadertools/smolv-decode, tools/SmolvDecode/build.sh) and cross-compiles it with SPIRV-Cross
(work/shadertools/spirv-cross) into GLSL: the reference for the URP shaders the Quest build needs (with stereo
support, which none of the game's 20k compiled variants have).

Unity 6000.3 layout: each platform's blob is a table of entries (offset, length, segment: the table is segment 0,
large shaders carry their code in segments 1..n); each pass stage lists
m_PlayerSubPrograms for every platform at once (m_GpuProgramType tells them apart; blob index into that platform's
table) and, position for position, m_ParameterBlobIndices (a separate entry naming the uniforms).
The SPIR-V has its names stripped; the parameter entry's strings are written above the code to help read it.

Usage: <venv>/bin/python -I scripts/shader_spirv.py "<shader name>" [--keywords A,B] [--all] [--data <PEAK_Data>]
  -> work/shaders/<name>/s<subshader>.<pass>[.<n>].glsl   (default: the variant with the fewest keywords per pass;
     --keywords: the variant whose keywords include these; --all: every variant)
A Vulkan entry holds all of a variant's stages (fragment first, then vertex), listed under progVertex.
"""

import argparse
import os
import re
import struct
import subprocess
import sys
from pathlib import Path

import lz4.block
import UnityPy

ROOT = Path(__file__).resolve().parent.parent
# smolv-decode and spirv-cross: work/shadertools for our builds, the kit's prebuilt/shadertools/<rid> for the builder
TOOLS = Path(os.environ.get("PEAKQUEST_SHADERTOOLS") or ROOT / "work" / "shadertools")


def tool(name: str) -> Path:
    """One of the shader tools, with .exe on Windows"""
    return TOOLS / (name + ".exe" if sys.platform == "win32" else name)
VULKAN = 18
DX11 = 4
SPIRV_PROGRAM = 25  # ShaderGpuProgramType.kShaderGpuProgramSPIRV
STAGES = ("progVertex", "progFragment", "progGeometry", "progHull", "progDomain")


def platform_segments(shader, typetree: dict, platform: int = VULKAN) -> list[bytes]:
    """A platform's blob: segment 0 is the entry table, large shaders spill their code into further segments"""
    platforms = list(typetree["platforms"])
    i = platforms.index(platform)
    listed = lambda v: v if isinstance(v, list) else [v]
    blob = bytes(typetree["compressedBlob"])
    return [lz4.block.decompress(blob[offset:offset + compressed], uncompressed_size=size)
            for offset, compressed, size in zip(*(listed(typetree[k][i]) for k in ("offsets", "compressedLengths", "decompressedLengths")))]


def entries(segments: list[bytes]) -> list[bytes]:
    table = segments[0]
    count = struct.unpack_from("<i", table, 0)[0]
    result = []
    for k in range(count):
        offset, length, segment = struct.unpack_from("<iii", table, 4 + 12 * k)
        result.append(segments[segment][offset:offset + length])
    return result


def input_signature(dxbc: bytes) -> str:
    """The vertex inputs of a DX11 program (its ISGN chunk): register (= the Vulkan location) and semantic. The SPIR-V
    has only locations, and which of COLOR and the TEXCOORDs a location is differs from shader to shader"""
    i = dxbc.find(b"ISGN")
    if i < 0:
        return "?"
    chunk = i + 8
    found = []
    for k in range(struct.unpack_from("<I", dxbc, chunk)[0]):
        name, index, _sv, _type, register = struct.unpack_from("<5I", dxbc, chunk + 8 + 24 * k)
        found.append(f"{register}:{dxbc[chunk + name:dxbc.index(b'\0', chunk + name)].decode()}{index}")
    return " ".join(found)


def smolv_modules(entry: bytes) -> list[bytes]:
    """The SMOL-V modules in a code entry, each running to the next one (the decoder stops at the declared size)"""
    starts = [m.start() for m in re.finditer(b"LOMS", entry)]
    return [entry[s:(starts[n + 1] if n + 1 < len(starts) else len(entry))] for n, s in enumerate(starts)]


def parameter_names(entry: bytes) -> list[str]:
    """Length-prefixed ASCII names in a parameter entry (uniforms, constant buffers, textures, samplers)"""
    names, i = [], 0
    while i + 4 <= len(entry):
        length = struct.unpack_from("<i", entry, i)[0]
        if 1 <= length <= 128 and i + 4 + length <= len(entry):
            raw = entry[i + 4:i + 4 + length]
            if re.fullmatch(rb"[A-Za-z_][A-Za-z0-9_\[\]]*", raw):
                names.append(raw.decode())
                i += 4 + ((length + 3) & ~3)
                continue
        i += 4
    return names


def parameter_offsets(entry: bytes) -> list[tuple[str, int, int, int]]:
    """(name, rows, columns, byte offset) of the constant buffer members in a parameter entry: each is a
    length-prefixed name, then int32s 0, rows, columns, 0, 0, offset (Unity 6000.3)"""
    found, i = [], 0
    while i + 4 <= len(entry):
        length = struct.unpack_from("<i", entry, i)[0]
        if 1 <= length <= 128 and i + 4 + length <= len(entry):
            raw = entry[i + 4:i + 4 + length]
            if re.fullmatch(rb"[A-Za-z_][A-Za-z0-9_\[\]]*", raw):
                j = i + 4 + ((length + 3) & ~3)
                if j + 24 <= len(entry):
                    zero, rows, cols, _a, _b, offset = struct.unpack_from("<6i", entry, j)
                    if zero == 0 and 1 <= rows <= 4 and 1 <= cols <= 4 and 0 <= offset < 65536:
                        found.append((raw.decode(), rows, cols, offset))
                        i = j + 24
                        continue
                i += 4 + ((length + 3) & ~3)
                continue
        i += 4
    return found


def texture_bindings(entry: bytes) -> list[tuple[int, str]]:
    """(Vulkan binding, name) of the textures in a parameter entry: each is a length-prefixed name, then int32s 0 and
    the stages that read it (0x04000000 vertex, 0x08000000 fragment) | binding (the sampler's binding follows)"""
    found, i = [], 0
    while i + 4 <= len(entry):
        length = struct.unpack_from("<i", entry, i)[0]
        if 1 <= length <= 128 and i + 4 + length <= len(entry):
            raw = entry[i + 4:i + 4 + length]
            if re.fullmatch(rb"[A-Za-z_][A-Za-z0-9_]*", raw):
                j = i + 4 + ((length + 3) & ~3)
                if j + 8 <= len(entry):
                    zero, slot = struct.unpack_from("<2i", entry, j)
                    if zero == 0 and slot & ~0xFF and not slot & ~0x0C0000FF:
                        found.append((slot & 0xFF, raw.decode()))
                i = j
                continue
        i += 4
    return sorted(set(found))


def to_glsl(module: bytes, work: Path) -> str:
    smolv, spv = work / "m.smolv", work / "m.spv"
    smolv.write_bytes(module)
    subprocess.run([tool("smolv-decode"), smolv, spv], check=True)
    out = subprocess.run([tool("spirv-cross"), spv, "--version", "450", "--vulkan-semantics"], check=True, capture_output=True, text=True)
    return out.stdout


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("shader")
    parser.add_argument("--keywords", default="")
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--data", type=Path, default=ROOT / "work" / "game" / "PEAK_Data")
    args = parser.parse_args()
    wanted = {k for k in args.keywords.split(",") if k}

    for name in ("smolv-decode", "spirv-cross"):
        if not tool(name).exists():
            print(f"missing {tool(name)} (tools/SmolvDecode/build.sh; SPIRV-Cross: see docs/feasibility.md)", file=sys.stderr)
            return 1

    # 2.6.b packed everything into data.unity3d; 3.0 ships separate serialized files
    packed = args.data / "data.unity3d"
    sources = [packed] if packed.exists() else sorted(
        p for p in args.data.iterdir()
        if re.fullmatch(r"(sharedassets\d+|resources|globalgamemanagers)\.assets|globalgamemanagers", p.name))
    env = UnityPy.load(*map(str, sources))
    for obj in env.objects:
        if obj.type.name != "Shader":
            continue
        tree = obj.read_typetree()
        form = tree["m_ParsedForm"]
        if form["m_Name"] != args.shader:
            continue

        blobs = entries(platform_segments(obj, tree))
        dx11 = entries(platform_segments(obj, tree, DX11)) if DX11 in list(tree["platforms"]) else []
        names = form["m_KeywordNames"]
        out = ROOT / "work" / "shaders" / re.sub(r"[^A-Za-z0-9_.-]", "_", args.shader)
        out.mkdir(parents=True, exist_ok=True)
        written = 0
        for s, subshader in enumerate(form["m_SubShaders"]):
            for p, render_pass in enumerate(subshader["m_Passes"]):
                pass_name = render_pass["m_State"]["m_Name"] or f"pass{p}"
                for stage in STAGES:
                    program = render_pass[stage]
                    tier = next((t for t in reversed(program["m_PlayerSubPrograms"]) if t), [])
                    params = next((t for t in reversed(program["m_ParameterBlobIndices"]) if t), [])
                    variants = []
                    for n, sub in enumerate(tier):
                        if sub["m_GpuProgramType"] != SPIRV_PROGRAM:
                            continue
                        keywords = [names[i] for i in sub["m_KeywordIndices"] if i < len(names)]
                        if wanted and not wanted <= set(keywords):
                            continue
                        variants.append((len(keywords), n, sub, keywords))
                    if not variants:
                        continue
                    chosen = sorted(variants) if args.all else [min(variants)]
                    for _, n, sub, keywords in chosen:
                        modules = smolv_modules(blobs[sub["m_BlobIndex"]])
                        if not modules:
                            continue
                        param_names = parameter_names(blobs[params[n]]) if n < len(params) else []
                        offsets = parameter_offsets(blobs[params[n]]) if n < len(params) else []
                        textures = texture_bindings(blobs[params[n]]) if n < len(params) else []
                        inputs = ""
                        if stage == "progVertex" and dx11:
                            # the same variant if there is one (the vertex inputs rarely differ between variants)
                            others = [d for d in tier if d["m_GpuProgramType"] != SPIRV_PROGRAM]
                            dx = next((d for d in others if d["m_KeywordIndices"] == sub["m_KeywordIndices"]),
                                      others[0] if others else None)
                            if dx is not None:
                                inputs = f"// vertex inputs (location:semantic, from the DX11 program): {input_signature(dx11[dx['m_BlobIndex']])}\n"
                        header = (f"// {args.shader} subshader {s} pass {pass_name} {stage} variant {n}\n"
                                  f"// keywords: {' '.join(keywords) or '(none)'}\n"
                                  + inputs +
                                  f"// textures (binding:name): {' '.join(f'{b}:{t}' for b, t in textures)}\n" +
                                  f"// parameters (declaration order, names stripped from SPIR-V): {' '.join(param_names)}\n"
                                  f"// members (name@byte offset, rows x columns): "
                                  f"{' '.join(f'{name}@{off}({r}x{c})' for name, r, c, off in offsets)}\n")
                        suffix = f".{n}" if args.all else ""
                        label = "" if stage == "progVertex" else f".{stage[4:].lower()}"
                        path = out / f"s{s}.{pass_name}{label}{suffix}.glsl"
                        text = header + "".join(f"\n// ---- module {k} ----\n" + to_glsl(m, out) for k, m in enumerate(modules))
                        path.write_text(text, encoding="utf-8", newline="\n")
                        written += 1
        for tmp in ("m.smolv", "m.spv"):
            (out / tmp).unlink(missing_ok=True)
        print(f"{args.shader}: {written} programs -> {out}")
        return 0

    print(f"shader {args.shader!r} not found", file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
