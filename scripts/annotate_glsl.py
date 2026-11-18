"""Names for the members of the uniform blocks in a GLSL dump of scripts/shader_spirv.py.

SPIRV-Cross names constant buffer members _m0, _m1...: SPIR-V from Unity has its names stripped. The dump's header
lists every member with its byte offset (from the program's parameter entry). Each block's member offsets are
computed here with std140 rules and matched against those names: the entry lists each constant buffer's members in
alphabetical order, so a run of alphabetically ordered names is one buffer, and a block takes the run whose offsets
and sizes fit it best. References get the name as a comment: _34._m15/*_BaseSmooth*/.

Usage: python3 scripts/annotate_glsl.py <dump.glsl> [...]   (rewrites the files in place; running twice is harmless)
"""

import re
import sys
from pathlib import Path

SIZES = {"float": (4, 4, 1), "int": (4, 4, 1), "uint": (4, 4, 1), "bool": (4, 4, 1),
         "vec2": (8, 8, 2), "ivec2": (8, 8, 2), "uvec2": (8, 8, 2),
         "vec3": (12, 16, 3), "ivec3": (12, 16, 3), "uvec3": (12, 16, 3),
         "vec4": (16, 16, 4), "ivec4": (16, 16, 4), "uvec4": (16, 16, 4),
         "mat4": (64, 16, 16), "mat3": (48, 16, 12), "mat2": (32, 16, 4)}
BLOCK = re.compile(r"uniform (\w+)\s*\{(.*?)\}\s*(\w+);", re.S)
MEMBER = re.compile(r"(?:layout\([^)]*\)\s*)?(\w+) (_m\d+)(?:\[(\d+)\])?;")
HEADER = re.compile(r"// members \(name@byte offset, rows x columns\): (.*)")


def block_layout(body: str) -> dict[str, tuple[int, int]]:
    """member -> (offset, component count) under std140"""
    offset, layout = 0, {}
    for type_name, member, count in MEMBER.findall(body):
        size, align, comps = SIZES.get(type_name, (16, 16, 4))
        if count:
            align, size = 16, max(16, align) * int(count)  # std140 arrays: every element on 16 bytes
        offset = (offset + align - 1) // align * align
        layout[member] = (offset, comps)
        offset += size
    return layout


def runs(names: list[tuple[str, int, int]]) -> list[list[tuple[str, int, int]]]:
    """Split the header's members into alphabetically ordered runs (one constant buffer each)"""
    result: list[list[tuple[str, int, int]]] = []
    for item in names:
        if result and item[0].lower() >= result[-1][-1][0].lower():
            result[-1].append(item)
        else:
            result.append([item])
    return result


def annotate(path: Path) -> int:
    text = path.read_text()
    match = HEADER.search(text)
    if not match:
        return 0
    members = []
    for token in match[1].split():
        m = re.fullmatch(r"(.+)@(\d+)\((\d)x(\d)\)", token)
        if m:
            members.append((m[1], int(m[2]), int(m[3]) * int(m[4])))
    candidates = runs(members)
    named = 0
    for block_type, body, instance in BLOCK.findall(text):
        layout = block_layout(body)
        best, best_score = None, 0
        for run in candidates:
            by_offset = {(off, comps): name for name, off, comps in run}
            score = sum(1 for off, comps in layout.values() if (off, comps) in by_offset)
            if score > best_score:
                best, best_score = by_offset, score
        if not best:
            continue
        for member, key in layout.items():
            name = best.get(key)
            if name:
                text, n = re.subn(rf"\b{instance}\.{member}\b(?!/\*)", f"{instance}.{member}/*{name}*/", text)
                named += n
    path.write_text(text)
    return named


def main() -> int:
    for arg in sys.argv[1:]:
        print(f"{arg}: {annotate(Path(arg))} references named")
    return 0


if __name__ == "__main__":
    sys.exit(main())
