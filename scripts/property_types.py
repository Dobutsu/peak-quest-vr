"""Colour properties back to Color in shader files, as the game declares them.

AssetRipper exports every Color property as Vector ([HDR] _BaseColor ("BaseColor", Vector)). Unity converts a Color
from sRGB to linear for the GPU in a linear-space project and passes a Vector as it is, so with the export's Properties
block every material colour reaches the shader too bright and washed out (the beach sand pale instead of orange, the
Airport floor without its pattern). The types come from the game's serialized shaders (m_PropInfo: 0 Color, 1 Vector).

Usage: python3 scripts/property_types.py <file.shader>...   (rewrites the files in place, prints what it changed)
"""

import re
import sys
from pathlib import Path

import UnityPy

sys.path.insert(0, str(Path(__file__).parent / "lib"))
from paths import GAME  # noqa: E402

DATA = GAME / "PEAK_Data"
COLOR, VECTOR = 0, 1
DECLARATION = re.compile(r'^(\s*(?:\[[^\]]*\]\s*)*)(\w+)(\s*\("[^"]*",\s*)(Color|Vector)(\))', re.M)


def game_property_types(data: Path = DATA) -> dict[str, dict[str, int]]:
    """Shader name -> {property: m_Type} for every shader in the game's assets"""
    sources = sorted(p for p in data.iterdir()
                     if re.fullmatch(r"(sharedassets\d+|resources|globalgamemanagers)\.assets|globalgamemanagers", p.name))
    types = {}
    for obj in UnityPy.load(*map(str, sources)).objects:
        if obj.type.name != "Shader":
            continue
        form = obj.read_typetree()["m_ParsedForm"]
        types[form["m_Name"]] = {p["m_Name"]: p["m_Type"] for p in form["m_PropInfo"]["m_Props"]}
    return types


def fix(text: str, types: dict[str, int]) -> tuple[str, list[str]]:
    """The text with each Color/Vector declaration typed as in <types>; and the names changed"""
    changed = []

    def retype(m: re.Match) -> str:
        want = {COLOR: "Color", VECTOR: "Vector"}.get(types.get(m[2]))
        if want is None or want == m[4]:
            return m[0]
        changed.append(m[2])
        return f"{m[1]}{m[2]}{m[3]}{want}{m[5]}"

    start = text.find("Properties")
    end = text.find("\n\t}\n", start)
    if start < 0 or end < 0:
        return text, changed
    return text[:start] + DECLARATION.sub(retype, text[start:end]) + text[end:], changed


def main() -> int:
    types = game_property_types()
    for path in map(Path, sys.argv[1:]):
        text = path.read_text()
        name = re.match(r'Shader "(?:PeakQuestOriginal/)?([^"]+)"', text)
        if not name or name[1] not in types:
            print(f"{path.name}: not a game shader, left as it is")
            continue
        text, changed = fix(text, types[name[1]])
        if changed:
            path.write_text(text, newline="\n")
            print(f"{path.name}: {len(changed)} to Color ({', '.join(changed[:6])}{', ...' if len(changed) > 6 else ''})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
