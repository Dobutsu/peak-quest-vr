"""Port a PEAK shader to the Quest with stereo support, automatically, from its compiled Vulkan programs.

The rewritten shaders in unity-tools/Shaders are hand-written from the game's programs; this does the same mechanically
for the long tail. For every pass (MotionVectors left out) and every combination of the material's keywords (Toggle and
KeywordEnum properties, at most 4 combinations a pass), it takes the game's Vulkan variant with the fewest other
keywords (so no shadow keywords: shadows are off on the Quest), cross-compiles both stages to HLSL with SPIRV-Cross and
makes them a URP pass:
  - constant buffer members (names stripped from the SPIR-V) are named by byte offset from the program's parameter
    entry and read from Unity's own variables: matrices through the UNITY_MATRIX_* macros (per eye under single pass
    instanced / multiview, per instance under GPU instancing), _WorldSpaceCameraPos per eye, material properties from a
    CBUFFER UnityPerMaterial, other globals by name;
  - textures and samplers named from the parameter entry's bindings; the camera's depth, opaque and normals textures
    become texture arrays under stereo (TEXTURE2D_X);
  - vertex inputs get their semantics from the DX11 program's input signature (Vulkan locations are the inputs it reads,
    in register order); the stereo and instancing plumbing is added; the Vulkan clip space y flip removed;
  - render state and tags from the shader's serialized form; the Properties block from the export's dummy.

The shaders it ports are listed in unity-tools/ported-shaders.txt and made at build time from the player's own copy
of the game (make-project.sh, the builder's project step): they are the game's programs cross-compiled, so the
repository and the builder's kit never carry them. scene_reads() and SHADER_FIXES are the port's own changes.
Usage: <venv>/bin/python -I scripts/port_shader.py "<shader name>" [--out work/ported-shaders] [--data <PEAK_Data>]
                                                  [--project <Unity project with the export's dummies>]
  -> <out>/<the dummy's file name>.shader  (prints what it could not name)
"""

import argparse
import itertools
import json
import re
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

import UnityPy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import add_motion_pass  # noqa: E402
import property_types as PT  # noqa: E402
import shader_spirv as S  # noqa: E402
sys.path.insert(0, str(Path(__file__).resolve().parent / "lib"))
from paths import builtin_packages  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "work" / "project"

# Unity's matrices: the game's programs hold them as arrays of columns
MATRICES = {
    "unity_ObjectToWorld": "UNITY_MATRIX_M", "unity_WorldToObject": "UNITY_MATRIX_I_M",
    "unity_MatrixVP": "UNITY_MATRIX_VP", "unity_MatrixV": "UNITY_MATRIX_V", "unity_MatrixInvV": "UNITY_MATRIX_I_V",
    "unity_MatrixP": "UNITY_MATRIX_P", "unity_MatrixInvP": "UNITY_MATRIX_I_P", "unity_MatrixInvVP": "UNITY_MATRIX_I_VP",
    "glstate_matrix_projection": "UNITY_MATRIX_P", "unity_CameraProjection": "UNITY_MATRIX_P",
    "unity_CameraInvProjection": "UNITY_MATRIX_I_P", "unity_MatrixPreviousM": "UNITY_PREV_MATRIX_M",
    "unity_MatrixPreviousMI": "UNITY_PREV_MATRIX_I_M",
}
# URP's arrays of matrices (the shadow cascades), and their lengths
ARRAYS = {"_MainLightWorldToShadow": 5, "_AdditionalLightsWorldToShadow": 32}
# The camera's screen textures, texture arrays under stereo
SCREEN_TEXTURES = {"_CameraDepthTexture", "_CameraOpaqueTexture", "_CameraNormalsTexture", "_BlitTexture",
                   "_CameraDepthAttachment", "_CameraColorTexture"}
# Render targets the post effects read (texture arrays under stereo too); their asset textures (LUTs, noise) stay 2D
POST_EFFECT_TARGETS = {"_MainTex", "_BloomTex", "_BlurredTex", "_AO", "_SunshaftBuffer", "_AutoExposureTex", "_ColorTex",
                       "_DepthTex", "_HBAOTex", "_NormalsTex", "_MotionVectorTexture", "_GBuffer2"}
POST_EFFECTS = re.compile(r"Hidden/SC Post Effects/|Hidden/Universal Render Pipeline/HBAO")
# URP declares these only with keywords the Quest does not use: additional lights' shadows (per-light arrays) and
# the cluster light loop of Forward+ (_FPParams). Screen_Scanline did not compile with them named (sp38): left at 0
NOT_ON_QUEST = ("_AdditionalShadow", "_AdditionalLightsWorldToShadow", "_FPParams")
CBUFFER_GROUPS = ("UnityPerDraw", "UnityPerMaterial", "LightShadows", "UnityPerCamera", "UnityPerFrame")
TYPES = {(1, 1): "float", (1, 2): "float2", (1, 3): "float3", (1, 4): "float4", (4, 4): "float4x4"}
SEMANTIC = {"POSITION": "POSITION", "NORMAL": "NORMAL", "TANGENT": "TANGENT", "COLOR": "COLOR", "TEXCOORD": "TEXCOORD"}
STATE_CULL = {0: "Off", 1: "Front", 2: "Back"}
STATE_ZTEST = {0: "Never", 1: "Never", 2: "Less", 3: "Equal", 4: "LEqual", 5: "Greater", 6: "NotEqual", 7: "GEqual",
               8: "Always"}
BLEND = ["Zero", "One", "DstColor", "SrcColor", "OneMinusDstColor", "SrcAlpha", "OneMinusSrcColor", "DstAlpha",
         "OneMinusDstAlpha", "SrcAlphaSaturate", "OneMinusSrcAlpha"]
BLEND_OP = ["Add", "Sub", "RevSub", "Min", "Max"]
LIGHT_MODES = {"FORWARDBASE": "SRPDefaultUnlit", "ALWAYS": "SRPDefaultUnlit", "SHADOWCASTER": "ShadowCaster",
               "DEPTHONLY": "DepthOnly", "DEPTHNORMALSONLY": "DepthNormalsOnly", "DEPTHNORMALS": "DepthNormals",
               "UNIVERSALFORWARD": "UniversalForward", "UNIVERSALFORWARDONLY": "UniversalForwardOnly",
               "SRPDEFAULTUNLIT": "SRPDefaultUnlit", "UNIVERSAL2D": "Universal2D"}


def value(v):
    return v["val"] if isinstance(v, dict) and "val" in v else v


# ---- the game's data ----

def texture_bindings(entry: bytes) -> dict[int, tuple[str, int | None]]:
    """{texture binding: (name, sampler binding)} from a parameter entry"""
    found, i = {}, 0
    while i + 4 <= len(entry):
        length = struct.unpack_from("<i", entry, i)[0]
        if 1 <= length <= 128 and i + 4 + length <= len(entry):
            raw = entry[i + 4:i + 4 + length]
            if re.fullmatch(rb"[A-Za-z_][A-Za-z0-9_]*", raw):
                j = i + 4 + ((length + 3) & ~3)
                if j + 12 <= len(entry):
                    zero, slot, sampler = struct.unpack_from("<3i", entry, j)
                    # the stages that read it in the top bits (0x04000000 vertex, 0x08000000 fragment), the binding below
                    if zero == 0 and slot & ~0xFF and not slot & ~0x0C0000FF:
                        found[slot & 0xFF] = (raw.decode(), sampler & 0xFF if sampler != -1 and not sampler & ~0x0C0000FF else None)
                i = j
                continue
        i += 4
    return found


def groups_of(entry: bytes) -> dict[str, list[tuple[str, int, int, int]]]:
    """{constant buffer group: [(name, rows, cols, offset)]} from a parameter entry: the names list each group's
    header then its members; parameter_offsets gives the members with their offsets in the same order"""
    names = S.parameter_names(entry)
    offsets = S.parameter_offsets(entry)
    groups: dict[str, list] = {}
    k, current = 0, None
    for n in names:
        if n in CBUFFER_GROUPS or re.fullmatch(r"[PVH]?Globals\d*", n) or re.fullmatch(r"\$Globals", n):
            current = n
            groups.setdefault(current, [])
            continue
        if k < len(offsets) and offsets[k][0] == n:
            # Consumed even outside a known group (URP's AdditionalLights buffer, first in Screen_Scanline's forward
            # pass): unconsumed, it stopped every later member from being named and the screen read all zeros (sp37)
            if current is not None:
                groups[current].append(offsets[k])
            k += 1
    return groups


def cbuffer_bindings(entry: bytes) -> dict[int, str]:
    """{Vulkan binding (set 1): constant buffer group} from a parameter entry: each group's name is followed (in its
    binding record) by 1 and the stages that read it | set << 16 | binding"""
    found = {}
    for m in re.finditer(rb"(UnityPerDraw|UnityPerMaterial|LightShadows|UnityPerCamera|UnityPerFrame|[PVH]?Globals\d*|\$Globals)", entry):
        start = m.start() - 4
        if start < 0 or struct.unpack_from("<i", entry, start)[0] != len(m[0]):
            continue
        j = start + 4 + ((len(m[0]) + 3) & ~3)
        if j + 8 <= len(entry):
            one, flags = struct.unpack_from("<2i", entry, j)
            if one == 1 and (flags >> 16) & 0xFF == 1 and not flags & ~0x0CFFFFFF:
                found[flags & 0xFF] = m[0].decode()
    return found


def input_signature(dxbc: bytes) -> list[tuple[str, int]]:
    """The DX11 vertex inputs the program reads, in register order: [(semantic, index)]. System values (SV_VertexID,
    SV_InstanceID) are Vulkan built-ins, not locations: Peak/Grass reads SV_VertexID between TANGENT and TEXCOORD0,
    and counting it shifted TEXCOORD0 onto a second SV_VertexID (the pass did not compile)"""
    i = dxbc.find(b"ISGN")
    if i < 0:
        return []
    chunk, used = i + 8, []
    for k in range(struct.unpack_from("<I", dxbc, chunk)[0]):
        name, index, _sv, _type, register, _mask, rw = struct.unpack_from("<5IBB", dxbc, chunk + 8 + 24 * k)
        semantic = dxbc[chunk + name:dxbc.index(b"\0", chunk + name)].decode()
        if rw and not semantic.startswith("SV_"):
            used.append((register, semantic, index))
    return [(s, i) for _r, s, i in sorted(used)]


# ---- URP's declarations ----

def package_dir(name: str) -> Path | None:
    """A package as the project resolves it: embedded in Packages/ (URP, embed-urp.sh / embed_urp.py), the cache, or
    the editor's built-in packages"""
    embedded = PROJECT / "Packages" / name
    if embedded.is_dir():
        return embedded
    cached = next((PROJECT / "Library" / "PackageCache").glob(name + "@*"), None)
    if cached:
        return cached
    builtin = builtin_packages() / name
    return builtin if builtin.is_dir() else None


def urp_declared() -> set[str]:
    """Names URP's Core.hlsl and Lighting.hlsl (with what they include) declare or define"""
    seen, names = set(), set()

    def visit(path: Path):
        if path in seen or not path.exists():
            return
        seen.add(path)
        text = path.read_text(errors="replace")
        names.update(re.findall(r"^\s*(?:uniform\s+)?(?:float|half|real|int|uint|bool|min16float)[0-9x]*\s+(\w+)\s*(?:\[[^\]]*\])?\s*;", text, re.M))
        names.update(re.findall(r"\b(?:TEXTURE2D|TEXTURE2D_X|TEXTURE3D|TEXTURECUBE|TEXTURE2D_ARRAY|TEXTURE2D_SHADOW|SAMPLER|SAMPLER_CMP|TEXTURECUBE_ARRAY|TEXTURE2D_X_FLOAT)\s*\(\s*(\w+)", text))
        names.update(re.findall(r"^\s*#\s*define\s+(\w+)", text, re.M))
        names.update(re.findall(r"^\s*(?:CBUFFER_START|UNITY_DOTS_INSTANCED_PROP)\s*\(\s*\w+\s*,?\s*(\w+)", text, re.M))
        for inc in re.findall(r'#\s*include\s+"([^"]+)"', text):
            m = re.match(r"Packages/(com\.unity\.[\w.-]+)/(.*)", inc)
            if m:
                if package_dir(m[1]):
                    visit(package_dir(m[1]) / m[2])
            else:
                visit(path.parent / inc)

    urp = package_dir("com.unity.render-pipelines.universal")
    for f in ("ShaderLibrary/Core.hlsl", "ShaderLibrary/Lighting.hlsl"):
        visit(urp / f)
    # declared only with Forward+ (not on the Quest)
    return {n for n in names if not n.startswith("urp_ReflProbes")}


# ---- one stage ----

def cross(module: bytes, work: Path) -> tuple[str, dict]:
    smolv, spv = work / "m.smolv", work / "m.spv"
    smolv.write_bytes(module)
    subprocess.run([S.tool("smolv-decode"), smolv, spv], check=True, capture_output=True)
    hlsl = subprocess.run([S.tool("spirv-cross"), spv, "--hlsl", "--shader-model", "50"], check=True, capture_output=True, text=True).stdout
    reflect = json.loads(subprocess.run([S.tool("spirv-cross"), spv, "--reflect"], check=True, capture_output=True, text=True).stdout)
    return hlsl, reflect


class Stage:
    """One stage's HLSL from SPIRV-Cross, made a function of the pass"""

    def __init__(self, hlsl: str, reflect: dict, prefix: str, groups: dict, textures: dict, urp: set, material: dict,
                 globals_: dict, notes: list, bindings: dict):
        self.mode = reflect["entryPoints"][0]["mode"]
        self.prefix = prefix
        self.notes = notes
        self.inits: list[str] = []
        self.statics: list[str] = []
        text = hlsl

        # Constant buffers -> statics filled from Unity's variables
        types = reflect.get("types", {})
        for ubo in reflect.get("ubos", []):
            members = types[ubo["type"]]["members"]
            group = bindings.get(ubo.get("binding")) or self.best_group(members, groups, self.mode)
            named = {o: (n, r, c) for n, r, c, o in groups.get(group, [])}
            for m in members:
                var = f"_{ubo['name'].split('_')[-1]}{m['name']}"
                decl = re.search(rf"^\s*(\w+(?:<[^>]*>)?)\s+{re.escape(var)}(\[\d+\])?\s*:\s*packoffset\([^)]*\);", text, re.M)
                if not decl:
                    continue
                hlsl_type, array = decl[1], decl[2] or ""
                self.statics.append(f"static {hlsl_type} {var}{array};")
                self.inits.append(self.fill(var, hlsl_type, array, m["offset"], groups.get(group, []), group, urp,
                                            material, globals_))
            text = re.sub(rf"cbuffer\s+{re.escape(ubo['name'])}\b.*?\}};\s*", "", text, flags=re.S)

        # Textures and samplers
        self.textures: list[str] = []
        renames: dict[str, str] = {}
        for image in reflect.get("separate_images", []) + reflect.get("textures", []):
            binding = image.get("binding")
            name, sampler_binding = textures.get(binding, (None, None))
            if name is None:
                name = f"_PQ_Texture{binding}"
                notes.append(f"texture binding {binding} unnamed")
            renames[image["name"]] = name
            if image in reflect.get("textures", []):
                renames[f"_{image['name']}_sampler"] = f"sampler{name}"
        for sampler in reflect.get("separate_samplers", []):
            owner = next((n for b, (n, sb) in textures.items() if sb == sampler.get("binding")), None)
            renames[sampler["name"]] = f"sampler{owner}" if owner else f"sampler_linear_repeat_{sampler.get('binding')}"
        # The shadow map's comparison sampler is URP's
        for cmp in re.findall(r"^SamplerComparisonState\s+(\w+)", text, re.M):
            renames[cmp] = "sampler_LinearClampCompare"
        for old, new in sorted(renames.items(), key=lambda kv: -len(kv[0])):
            text = re.sub(rf"\b{re.escape(old)}\b", new, text)
        decls = re.findall(r"^(Texture\w+(?:<[^>]*>)?|Sampler\w*)\s+(\w+)\s*:\s*register\([^)]*\);\s*$", text, re.M)
        text = re.sub(r"^(Texture\w+(?:<[^>]*>)?|Sampler\w*)\s+(\w+)\s*:\s*register\([^)]*\);\s*\n", "", text, flags=re.M)
        for kind, name in decls:
            self.textures.append((kind, name))

        # Stage-local names get the stage's prefix (both stages share the pass's file)
        local = r"\b(_\d+(?:_\w+)?|vs_TEXCOORD\d+|gl_\w+|stage_input|stage_output|SPIRV_Cross_\w+|vert_main|frag_main|spv\w+)\b"
        text = re.sub(local, lambda m: prefix + m[1], text)
        self.statics = [re.sub(local, lambda m: prefix + m[1], x) for x in self.statics]
        self.inits = [re.sub(r"(?:^|(?<=\s))(_\d+_m\d+)", lambda m: prefix + m[1], x) for x in self.inits]
        self.text = text

    @staticmethod
    def best_group(members, groups, mode) -> str | None:
        """The parameter group whose members fit the block: same offsets and sizes; on a tie the stage's own globals
        (VGlobals for the vertex stage, PGlobals for the fragment one)"""
        sizes = {"vec4": 16, "vec3": 12, "vec2": 8, "float": 4, "int": 4, "uint": 4, "mat4": 64, "ivec4": 16}
        best, score = None, None
        for g, names in groups.items():
            at = {o: r * c * 4 for _n, r, c, o in names}
            s = 0
            for m in members:
                size = sizes.get(m["type"], 16) * (m["array"][0] if m.get("array") else 1)
                if m["offset"] in at:
                    s += 2 if at[m["offset"]] == size else -2
            own = (mode == "vert" and g.startswith("V")) or (mode == "frag" and g.startswith("P"))
            key = (s, own)
            if score is None or key > score:
                best, score = g, key
        # Nothing fits (URP's Forward+ buffers: urp_ZBinBuffer's 1024 vectors, the lights' 256): zeros. Filled from
        # the globals, the cluster loop of Screen_Scanline read garbage and ran about a second a frame (sp44: 1 fps
        # inside the Airport's photo booth)
        return best if score is not None and score[0] > 0 else None

    def source_at(self, offset, comps, named, group, urp, material, globals_) -> str | None:
        """The HLSL expression for `comps` floats at byte `offset` of a constant buffer: from the named parameter that
        covers it (a matrix's column, a vector's components), None when nothing names it"""
        for n, rows, cols, start in named:
            size = (rows * 16 if rows > 1 else cols * 4) * (ARRAYS.get(n, 1))
            if not start <= offset < start + size:
                continue
            if n.startswith(NOT_ON_QUEST):
                return None
            if group == "UnityPerMaterial":
                material.setdefault(n, TYPES.get((rows, cols), "float4"))
            elif n not in urp and n not in MATRICES:
                globals_.setdefault(n, TYPES.get((rows, cols), "float4"))
            if rows == 4 and cols == 4:
                src = MATRICES.get(n, n)
                if n in ARRAYS:
                    src = f"{n}[{(offset - start) // 64}]"
                column = (offset - start) // 16 % 4
                expr = f"transpose({src})[{column}]"
                return expr if comps == 4 else f"{expr}.{'xyzw'[:comps]}"
            k = (offset - start) // 4
            have = min(comps, cols - k)
            part = n if cols == 1 else f"({n}).{'xyzw'[k:k + have]}"
            if have == comps:
                return part
            # a wider slot than the parameter (std140 padding): the rest is 0
            return f"float{comps}({part}{', 0' * (comps - have)})"
        return None

    def fill(self, var, hlsl_type, array, offset, named, group, urp, material, globals_) -> str:
        comps = {"float": 1, "int": 1, "uint": 1, "bool": 1, "float2": 2, "int2": 2, "float3": 3, "int3": 3,
                 "float4": 4, "int4": 4, "uint4": 4}.get(hlsl_type, 4)
        def one(target, off):
            src = self.source_at(off, comps, named, group, urp, material, globals_)
            return f"{target} = ({hlsl_type}){src};" if src else f"{target} = ({hlsl_type})0;"
        if array:
            return " ".join(one(f"{var}[{i}]", offset + 16 * i) for i in range(int(array[1:-1])))
        return one(var, offset)


# ---- the shader ----

def material_keywords(properties: str) -> list[list[str]]:
    """Groups of mutually exclusive keywords the material sets: [[KW]] for a Toggle, [[A, B, C]] for a KeywordEnum"""
    groups = [[kw] for kw in re.findall(r"\[Toggle\(\s*(\w+)\s*\)\]", properties)]
    for options, prop in re.findall(r"\[KeywordEnum\(\s*([^)]*)\)\]\s*(\w+)", properties):
        groups.append([f"{prop.upper()}_{o.strip().upper()}" for o in options.split(",")])
    return groups


def pass_block(form_pass, sub_state, stages, keyword_sets, dx_inputs, urp, material, globals_, textures_decl) -> str:
    st = form_pass["m_State"]
    tags = dict(st["m_Tags"]["tags"])
    mode = tags.get("LIGHTMODE", tags.get("LightMode", "SRPDefaultUnlit"))
    mode = LIGHT_MODES.get(mode.upper(), mode)
    rt = st["rtBlend0"]

    def prop(v):
        """A state value set from a material property ([_SrcBlend]), or None"""
        name = v.get("name") if isinstance(v, dict) else None
        return f"[{name}]" if name and name != "<noninit>" else None

    def pick(v, table, default):
        return prop(v) or table.get(int(value(v)), default) if isinstance(table, dict) else prop(v) or table[int(value(v))]

    src, dst = pick(rt["srcBlend"], BLEND, None), pick(rt["destBlend"], BLEND, None)
    srca, dsta = pick(rt["srcBlendAlpha"], BLEND, None), pick(rt["destBlendAlpha"], BLEND, None)
    op = prop(rt["blendOp"]) or (BLEND_OP[int(value(rt["blendOp"]))] if int(value(rt["blendOp"])) < len(BLEND_OP) else "Add")
    mask = int(value(rt["colMask"]))
    mask_text = prop(rt["colMask"]) or "".join(c for c, bit in zip("RGBA", (8, 4, 2, 1)) if mask & bit) or "0"
    # a built-in pipeline light mode (FORWARDBASE, ALWAYS): no tag at all; a skybox pass tagged SRPDefaultUnlit is
    # not drawn by URP's skybox draw (the sky was black)
    untagged = tags.get("LIGHTMODE", "").upper() in ("FORWARDBASE", "ALWAYS", "")
    zwrite = prop(st["zWrite"]) or ("On" if int(value(st["zWrite"])) else "Off")
    lines = [f'\t\tPass', '\t\t{', f'\t\t\tName "{st["m_Name"] or "Pass"}"'] + \
            ([] if untagged else [f'\t\t\tTags {{ "LightMode" = "{mode}" }}']) + [
             f'\t\t\tCull {pick(st["culling"], STATE_CULL, "Back")}',
             f'\t\t\tZWrite {zwrite}',
             f'\t\t\tZTest {pick(st["zTest"], STATE_ZTEST, "LEqual")}']
    if (src, dst) != ("One", "Zero") or (srca, dsta) != ("One", "Zero"):
        lines.append(f"\t\t\tBlend {src} {dst}, {srca} {dsta}")
        if op != "Add":
            lines.append(f"\t\t\tBlendOp {op}")
    if mask_text != "RGBA":
        lines.append(f"\t\t\tColorMask {mask_text}")
    # Stencil (Unity UI masks): only when the game's pass sets one
    sop = st["stencilOp"]
    ref = st["stencilRef"]
    if prop(ref) or int(value(ref)) or prop(sop["comp"]) or int(value(sop["comp"])) not in (0, 8):
        comps = ["Never", "Never", "Less", "Equal", "LEqual", "Greater", "NotEqual", "GEqual", "Always"]
        ops = ["Keep", "Zero", "Replace", "IncrSat", "DecrSat", "Invert", "IncrWrap", "DecrWrap"]
        lines += ["\t\t\tStencil", "\t\t\t{",
                  f"\t\t\t\tRef {prop(ref) or int(value(ref))}",
                  f"\t\t\t\tComp {pick(sop['comp'], comps, 'Always')}",
                  f"\t\t\t\tPass {pick(sop['pass'], ops, 'Keep')}",
                  f"\t\t\t\tFail {pick(sop['fail'], ops, 'Keep')}",
                  f"\t\t\t\tZFail {pick(sop['zFail'], ops, 'Keep')}",
                  f"\t\t\t\tReadMask {prop(st['stencilReadMask']) or int(value(st['stencilReadMask']))}",
                  f"\t\t\t\tWriteMask {prop(st['stencilWriteMask']) or int(value(st['stencilWriteMask']))}",
                  "\t\t\t}"]
    lines += ["", "\t\t\tHLSLPROGRAM", "\t\t\t#pragma vertex PQ_vert", "\t\t\t#pragma fragment PQ_frag",
              "\t\t\t#pragma multi_compile_instancing",
              "\t\t\t#include_with_pragmas \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl\"",
              "\t\t\t#pragma target 4.5"]
    for group in keyword_sets:
        lines.append(f"\t\t\t#pragma multi_compile_local _ {' '.join(group)}" if len(group) == 1 else
                     f"\t\t\t#pragma multi_compile_local {' '.join(group)}")
    lines += ['\t\t\t#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"',
              '\t\t\t#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"',
              '\t\t\t#include "PeakQuestPorted.hlsl"', ""]
    body = "\n".join(lines) + "\n"
    # one block a keyword combination; the last one also stands for any combination the game has no variant of
    for k, (condition, (vs, fs, semantics)) in enumerate(stages):
        if len(stages) > 1:
            body += f"\t\t\t#{'if ' + condition if k == 0 else ('else' if k == len(stages) - 1 else 'elif ' + condition)}\n"
        body += stage_code(vs, fs, semantics)
    if len(stages) > 1:
        body += "\t\t\t#endif\n"
    body += "\t\t\tENDHLSL\n\t\t}\n"
    # Sprites (unity_SpriteColor) are not drawn by the GPU Resident Drawer, and URP declares no unity_SpriteColor in
    # the DOTS variant: no DOTS_INSTANCING_ON for them
    if "unity_SpriteColor" in body:
        body = body.replace('\t\t\t#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"\n', "")
    return body


def stage_code(vs: Stage, fs: Stage, semantics: list[tuple[str, int]]) -> str:
    v, f = vs.text, fs.text
    # Vertex inputs: Unity's semantics, the instance id
    def input_semantics(m):
        loc = int(m[2])
        sem = semantics[loc] if loc < len(semantics) else ("TEXCOORD", 7)
        return f"{m[1]} : {sem[0]}{sem[1] if sem[0] in ('TEXCOORD', 'COLOR') else ''};"
    v = re.sub(r"(struct VSPIRV_Cross_Input\s*\{.*?)\};", lambda m: re.sub(
        r"(\w+\s+\w+)\s*:\s*TEXCOORD(\d+);", lambda mm: input_semantics((None, mm[1], mm[2])), m[1]) +
        "\tUNITY_VERTEX_INPUT_INSTANCE_ID\n};", v, flags=re.S)
    v = re.sub(r"(struct VSPIRV_Cross_Output\s*\{.*?)\};", r"\1\tUNITY_VERTEX_INPUT_INSTANCE_ID\n\tUNITY_VERTEX_OUTPUT_STEREO\n};", v, flags=re.S)
    if "struct FSPIRV_Cross_Input" not in f:
        f = re.sub(r"(FSPIRV_Cross_Output|void) main\(\)", r"struct FSPIRV_Cross_Input\n{\n};\n\n\1 main(FSPIRV_Cross_Input Fstage_input)", f)
    # the stereo fields (BLENDWEIGHT under multiview) may not follow a system value: before SV_Position
    def stereo_first(m):
        body = m[1]
        system = re.findall(r"^\s*\w+\s+\w+\s*:\s*SV_\w+;\s*$\n?", body, re.M)
        for line in system:
            body = body.replace(line, "")
        return body + "\tUNITY_VERTEX_INPUT_INSTANCE_ID\n\tUNITY_VERTEX_OUTPUT_STEREO\n" + "".join(system) + "};"
    f = re.sub(r"(struct FSPIRV_Cross_Input\s*\{.*?)\};", stereo_first, f, flags=re.S)
    # Unity flips y itself on Vulkan
    v = re.sub(r"^\s*Vgl_Position\.y\s*=\s*-Vgl_Position\.y;\s*$\n?", "", v, flags=re.M)
    # Entry points
    v = re.sub(r"VSPIRV_Cross_Output main\(VSPIRV_Cross_Input Vstage_input\)\s*\{",
               "VSPIRV_Cross_Output PQ_vert(VSPIRV_Cross_Input Vstage_input)\n{\n\tUNITY_SETUP_INSTANCE_ID(Vstage_input);\n"
               + "".join(f"\t{i}\n" for i in vs.inits), v)
    v = re.sub(r"(\n\s*return Vstage_output;)", "\n\tUNITY_TRANSFER_INSTANCE_ID(Vstage_input, Vstage_output);"
               "\n\tUNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(Vstage_output);\\1", v)
    f = re.sub(r"(FSPIRV_Cross_Output|void) main\(FSPIRV_Cross_Input Fstage_input\)\s*\{",
               r"\1 PQ_frag(FSPIRV_Cross_Input Fstage_input)\n{\n\tUNITY_SETUP_INSTANCE_ID(Fstage_input);"
               "\n\tUNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(Fstage_input);\n" + "".join(f"\t{i}\n" for i in fs.inits), f)
    statics = "\n".join(vs.statics + fs.statics)
    return f"{statics}\n{v}\n{f}\n"


def screen_texture_calls(text: str, screen: set[str]) -> str:
    """Sampling the camera's screen textures through the _X macros (texture arrays under stereo)"""
    for t in screen:
        text = re.sub(rf"\b{t}\.SampleLevel\(\s*(\w+)\s*,", rf"SAMPLE_TEXTURE2D_X_LOD({t}, \1,", text)
        text = re.sub(rf"\b{t}\.SampleBias\(\s*(\w+)\s*,\s*([^,]+?),\s*[^)]*\)", rf"SAMPLE_TEXTURE2D_X({t}, \1, \2)", text)
        text = re.sub(rf"\b{t}\.Sample\(\s*(\w+)\s*,", rf"SAMPLE_TEXTURE2D_X({t}, \1,", text)
        text = re.sub(rf"\b{t}\.Load\(", rf"PQ_LoadX({t}, ", text)
    return text


# ---- the scene's depth and colour copies on the Quest ----

DEPTH_READ = re.compile(r"SAMPLE_TEXTURE2D_X\(_CameraDepthTexture, (\w+), ([^;]*?)\)\.x;")
OPAQUE_READ = re.compile(r"SAMPLE_TEXTURE2D_X\(_CameraOpaqueTexture, (\w+), ([^;]*?)\)\.xyz;")
FORWARD = re.compile(r'\t\t\tTags \{ "LightMode" = "UniversalForward(?:Only)?" \}')
OPAQUE_NOTE = """// PeakQuest: the game's program reads _CameraDepthTexture in this opaque pass for a screen-space outline (the
// scene a few pixels away against this pixel). In the opaque pass the copy holds last frame's depth, and the
// on-tile frame has no copy at all: each read is the fragment's own depth instead, so the outline is not drawn
// (as W_Peak_Standard dropped its rim)
"""
ON_TILE = """#if defined(PEAKQUEST_ON_TILE)
    // No opaque copy on tile: the scene black, then white, and the blend's stand-in from the two
    PeakQuestSceneStandIn = 0.0;
    Ffrag_main();
    float4 PQ_out0 = {out};
    PeakQuestSceneStandIn = 1.0;
    Ffrag_main();
    {out} = PeakQuestFromTwo(PQ_out0, {out});
#else
    Ffrag_main();
#endif
"""


def scene_reads(body: str) -> str:
    """The forward pass's reads of the camera's depth and opaque copies, made right for the Quest. Transparent
    shaders read them through PeakQuestSceneDepth.hlsl (QuestTransparents draws them on tile with the depth buffer
    as an input attachment, PEAKQUEST_DEPTH_FETCH(_MS); without it, the copies); a shader reading the opaque copy
    runs twice on tile, over a black and a white scene, and blends the two (PEAKQUEST_ON_TILE). Opaque shaders read
    the fragment's own depth: there the copy is last frame's, and the on-tile frame has none."""
    queue = re.search(r'"Queue" = "(\w+)', body)
    transparent = bool(queue) and queue[1].startswith("Transparent")
    starts = [m.start() for m in re.finditer(r"^\t\tPass\n", body, re.M)] + [len(body)]
    out = [body[:starts[0]]]
    for a, b in zip(starts, starts[1:]):
        block = body[a:b]
        if FORWARD.search(block) and DEPTH_READ.search(block) or FORWARD.search(block) and OPAQUE_READ.search(block):
            if transparent:
                reads_opaque = bool(OPAQUE_READ.search(block))
                block = DEPTH_READ.sub(r"PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, \1, \2);", block)
                block = OPAQUE_READ.sub(r"PEAKQUEST_SCENE_COLOR(_CameraOpaqueTexture, \1, \2);", block)
                block = block.replace('\t\t\t#include "PeakQuestPorted.hlsl"\n',
                                      '\t\t\t#include "PeakQuestPorted.hlsl"\n'
                                      "\t\t\t#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS\n"
                                      '\t\t\t#include "PeakQuestSceneDepth.hlsl"\n', 1)
                if reads_opaque:
                    block = re.sub(r"^    Ffrag_main\(\);\n(    FSPIRV_Cross_Output Fstage_output;\n    Fstage_output\.\w+ = (\w+);)",
                                   lambda m: ON_TILE.replace("{out}", m[2]) + m[1], block, flags=re.M)
            elif DEPTH_READ.search(block):
                block = DEPTH_READ.sub("Fgl_FragCoord.z /* PeakQuest: the fragment's own depth, not _CameraDepthTexture (see below) */;", block)
                block = block.replace("void Ffrag_main()\n", OPAQUE_NOTE + "void Ffrag_main()\n", 1)
        out.append(block)
    return "".join(out)



def scouts_ui(body: str) -> str:
    """Scouts/UI (the paper panels): the paper texture and the overlay are sampled at the screen position, which in VR
    swims over the panels with the head; canvas units instead keep them on the panels"""
    position = re.search(r"float4 (V_\d+) : POSITION;", body)
    last = re.search(r"^    Vvs_TEXCOORD3 = float4\([^\n]*\);\n(?=    Vvs_TEXCOORD4\.w = 0\.0f;\n\})", body, re.M)
    if not position or not last:
        raise SystemExit("Scouts/UI: the vertex program changed, the canvas-space fix does not apply")
    fix = ("    // The paper texture and the overlay are sampled at this screen position: in VR they swam over the panels with the\n"
           "    // head. Canvas units instead (a 1920x1080 canvas spans 0-1 as the screen did), so they stay on the panels\n"
           f"    Vvs_TEXCOORD3 = float4({position[1]}.xy / float2(1920.0f, 1080.0f) + 0.5f, Vvs_TEXCOORD3.z, 1.0f);\n")
    return body[:last.end()] + fix + body[last.end():]


# Fixes for single shaders, by the game's shader name
SHADER_FIXES = {"Scouts/UI": scouts_ui}

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("shader")
    parser.add_argument("--out", type=Path, default=ROOT / "work" / "ported-shaders")
    parser.add_argument("--data", type=Path, default=ROOT / "work" / "game" / "PEAK_Data")
    parser.add_argument("--project", type=Path, help="the Unity project with the export's dummies (default work/project)")
    args = parser.parse_args()
    global PROJECT
    if args.project:
        PROJECT = args.project

    # The export's dummies are in Assets/Shader, a few in Assets/Resources/shaders (UI/Procedural UI Image...)
    exported = [*(PROJECT / "Assets" / "Shader").glob("*.shader"), *(PROJECT / "Assets" / "Resources" / "shaders").glob("*.shader")]
    dummy = next((p for p in exported if re.match(rf'Shader "{re.escape(args.shader)}"', p.read_text(errors="replace"))), None)
    if dummy is None or "DummyShaderTextExporter" not in dummy.read_text(errors="replace"):
        original = PROJECT / "Assets" / "PeakQuest" / "Resources" / "Originals"
        dummy = next((p for p in original.glob("*.shader") if re.match(rf'Shader "PeakQuestOriginal/{re.escape(args.shader)}"', p.read_text())), dummy)
    if dummy is None:
        print(f"no dummy for {args.shader}", file=sys.stderr)
        return 1
    dummy_text = dummy.read_text(errors="replace")
    properties = dummy_text[dummy_text.index("Properties"):dummy_text.index("\t}\n") + 3]
    properties = properties.replace("\t}\n", '\t\t[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1\n\t}\n', 1)
    keyword_groups = material_keywords(properties)

    sources = sorted(p for p in args.data.iterdir()
                     if re.fullmatch(r"(sharedassets\d+|resources|globalgamemanagers)\.assets|globalgamemanagers", p.name))
    env = UnityPy.load(*map(str, sources))
    tree = next((o.read_typetree() for o in env.objects if o.type.name == "Shader"
                 and o.read_typetree()["m_ParsedForm"]["m_Name"] == args.shader), None)
    if tree is None:
        print(f"shader {args.shader!r} not found", file=sys.stderr)
        return 1
    form = tree["m_ParsedForm"]
    # The export declares colours as Vector: back to Color, as the game has them (linear conversion)
    properties = PT.fix(properties, {q["m_Name"]: q["m_Type"] for q in form["m_PropInfo"]["m_Props"]})[0]
    names = form["m_KeywordNames"]
    vk = S.entries(S.platform_segments(None, tree))
    dx = S.entries(S.platform_segments(None, tree, S.DX11)) if S.DX11 in list(tree["platforms"]) else []
    urp = urp_declared()
    screen = SCREEN_TEXTURES | (POST_EFFECT_TARGETS if POST_EFFECTS.match(args.shader) else set())
    material: dict[str, str] = {}
    globals_: dict[str, str] = {}
    notes: list[str] = []
    material_kw = {k for g in keyword_groups for k in g}

    subshader = form["m_SubShaders"][0]
    passes = []
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp)
        for render_pass in subshader["m_Passes"]:
            pname = render_pass["m_State"]["m_Name"]
            if pname.upper() in ("MOTIONVECTORS", "META"):
                continue
            prog = render_pass["progVertex"]
            tier = next((t for t in reversed(prog["m_PlayerSubPrograms"]) if t), [])
            params = next((t for t in reversed(prog["m_ParameterBlobIndices"]) if t), [])
            vk_subs = [(n, s) for n, s in enumerate(tier) if s["m_GpuProgramType"] == S.SPIRV_PROGRAM]
            if not vk_subs:
                continue
            used_groups = [g for g in keyword_groups if any(names[i] in g for _n, s in vk_subs for i in s["m_KeywordIndices"] if i < len(names))]
            combos = [()] if not used_groups else list(itertools.product(*[([None] if len(g) == 1 else []) + g for g in used_groups]))[:4]
            stages = []
            for combo in combos:
                want = {k for k in combo if k}
                cands = []
                for n, s in vk_subs:
                    kws = {names[i] for i in s["m_KeywordIndices"] if i < len(names)}
                    if kws & material_kw == want:
                        cands.append((len(kws), n, s, kws))
                if not cands:
                    notes.append(f"{pname}: no variant for {sorted(want)}")
                    continue
                _, n, sub, kws = min(cands, key=lambda c: c[:2])
                modules = S.smolv_modules(vk[sub["m_BlobIndex"]])
                entry = vk[params[n]] if n < len(params) else b""
                groups = groups_of(entry)
                textures = texture_bindings(entry)
                crossed = [cross(m, work) for m in modules]
                vsrc = next(c for c in crossed if c[1]["entryPoints"][0]["mode"] == "vert")
                fsrc = next(c for c in crossed if c[1]["entryPoints"][0]["mode"] == "frag")
                bindings = cbuffer_bindings(entry)
                vs = Stage(*vsrc, "V", groups, textures, urp, material, globals_, notes, bindings)
                fs = Stage(*fsrc, "F", groups, textures, urp, material, globals_, notes, bindings)
                dsub = next((d for d in tier if d["m_GpuProgramType"] != S.SPIRV_PROGRAM and
                             {names[i] for i in d["m_KeywordIndices"] if i < len(names)} == kws), None) or \
                    next((d for d in tier if d["m_GpuProgramType"] != S.SPIRV_PROGRAM), None)
                semantics = input_signature(dx[dsub["m_BlobIndex"]]) if dsub is not None and dx else []
                condition = " && ".join(f"defined({k})" for k in combo if k) + \
                    (" && " if any(combo) and None in combo else "") + \
                    " && ".join(f"!defined({g[0]})" for g, k in zip(used_groups, combo) if k is None) if used_groups else ""
                stages.append((condition, (vs, fs, semantics)))
                for kind, tname in vs.textures + fs.textures:
                    textures_decl.setdefault(tname, kind)
            groups_used = [g for g in used_groups]
            passes.append(pass_block(render_pass, None, stages, groups_used, None, urp, material, globals_, textures_decl))

    # Shared declarations: material properties, globals, textures
    decl = ["\t\tHLSLINCLUDE", '\t\t#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"',
            "\t\tCBUFFER_START(UnityPerMaterial)"]
    decl += [f"\t\t\t{t} {n};" for n, t in sorted(material.items())]
    decl += ["\t\tCBUFFER_END"]
    decl += [f"\t\t{t} {n};" for n, t in sorted(globals_.items()) if n not in material]
    for tname, kind in sorted(textures_decl.items()):
        if tname in urp:
            continue
        if kind.startswith("Sampler"):
            decl.append(f"\t\t{kind} {tname};")
        elif tname in screen:
            decl.append(f"\t\tTEXTURE2D_X({tname});")
        else:
            decl.append(f"\t\t{kind} {tname};")
    decl.append("\t\tENDHLSL")

    tags = dict(subshader["m_Tags"]["tags"])
    tag_text = " ".join(f'"{k if k not in ("QUEUE",) else "Queue"}" = "{v}"' for k, v in tags.items()
                        if k in ("QUEUE", "RenderType", "RenderPipeline", "IgnoreProjector", "PreviewType"))
    if "RenderPipeline" not in tags:
        tag_text += ' "RenderPipeline" = "UniversalPipeline"'
    body = (f'Shader "{args.shader}" {{\n\t{properties}\n'
            f"\t// PEAK's {args.shader} ported to the Quest with stereo support by scripts/port_shader.py from the game's\n"
            f"\t// compiled Vulkan programs (SPIRV-Cross HLSL, constant buffers named by offset, Unity's stereo matrices)\n"
            f"\tSubShader\n\t{{\n\t\tTags {{ {tag_text} }}\n\n" + "\n".join(decl) + "\n\n" +
            screen_texture_calls("\n".join(passes), screen) + '\t}\n\tFallBack "Hidden/Universal Render Pipeline/FallbackError"\n}\n')
    # Application SpaceWarp's XRMotionVectors pass for the opaque ones
    body = add_motion_pass.add_pass(body) or body
    body = scene_reads(body)
    if args.shader in SHADER_FIXES:
        body = SHADER_FIXES[args.shader](body)
    out = args.out / dummy.name
    out.write_text(body, encoding="utf-8", newline="\n")
    print(f"{args.shader} -> {out} ({len(passes)} passes)")
    for n in sorted(set(notes)):
        print("  note:", n)
    return 0


textures_decl: dict[str, str] = {}

if __name__ == "__main__":
    sys.exit(main())
