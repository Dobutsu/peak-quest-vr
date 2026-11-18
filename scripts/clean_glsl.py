"""Shorter GLSL dumps of scripts/shader_spirv.py, for reading.

SPIRV-Cross writes every partial write of a vector as two lines, a temporary and a whole-vector rebuild:
    vec3 _498 = texture(...).xyz;
    _9 = vec4(_498.x, _498.y, _498.z, _9.w);
This folds such pairs into one masked write (_9.xyz = texture(...).xyz;) and drops the "vec4(v.x, v.y, v.z).x"
noise. Prints the result (the file is left as it is).

Usage: python3 scripts/clean_glsl.py <dump.glsl>
"""

import re
import sys

TEMP = re.compile(r"^(\s*)(?:vec[234]|float) (_\d+) = (.*);$")
REBUILD = re.compile(r"^\s*(_\d+(?:\.\w+)?) = vec([234])\((.*)\);$")
COMPONENTS = "xyzw"


def fold(temp: str, expr: str, target: str, args: list[str]) -> str | None:
    targets, sources = "", ""
    for k, arg in enumerate(args):
        arg = arg.strip()
        if arg == f"{target}.{COMPONENTS[k]}":
            continue
        match = re.fullmatch(rf"{temp}\.([xyzw])", arg)
        if not match:
            return None
        targets += COMPONENTS[k]
        sources += match[1]
    if not targets:
        return None
    source = expr if sources == COMPONENTS[:len(sources)] else f"({expr}).{sources}"
    return f"{target}.{targets} = {source};"


def main() -> int:
    lines = open(sys.argv[1]).read().splitlines()
    out, i = [], 0
    while i < len(lines):
        temp = TEMP.match(lines[i])
        rebuild = REBUILD.match(lines[i + 1]) if temp and i + 1 < len(lines) else None
        if temp and rebuild:
            folded = fold(temp[2], temp[3], rebuild[1], rebuild[3].split(", "))
            if folded:
                out.append(temp[1] + folded)
                i += 2
                continue
        out.append(lines[i])
        i += 1
    text = "\n".join(out)
    text = re.sub(r"vec[234]\(((_\d+)\.([xyzw]+))\.x, \2\.\3\.y(?:, \2\.\3\.z)?(?:, \2\.\3\.w)?\)", r"\1", text)
    print(text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
