"""Which shaders in a Quest APK can draw in single pass: per shader, how many of its vertex programs have a stereo
variant (STEREO_MULTIVIEW_ON or STEREO_INSTANCING_ON); and how many have a DOTS_INSTANCING_ON one (the GPU Resident
Drawer draws only renderers whose shaders have it).

A shader without one draws the right eye with the left eye's matrices: in single pass its objects stand elsewhere in
the right eye (2026-11-01: every TMP text in the main menu, because apk_shaders.py had put the game's PC programs in
place of TMP's). The game's own programs never have stereo variants (the PC build is not single pass); Unity's
compiles of the rewritten shaders (unity-tools/Shaders), of the packages' and of the built-in ones do.

Usage: <venv>/bin/python -I scripts/apk_stereo.py <apk> [> <apk without .apk>.stereo.tsv]
  -> lines "stereo variants <tab> DOTS variants <tab> vertex variants <tab> shader name" (files before 2026-11-01 20:00
     have no DOTS column); scripts/build-apk.sh writes it next to the APK
     and scripts/peak_views.py stereo checks a run's views against it
"""

import sys
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import UnityPy  # noqa: E402

from apk_shaders import serialized_files  # noqa: E402


def shader_stereo(tree: dict) -> tuple[int, int, int]:
    """(vertex programs with a stereo keyword, with DOTS_INSTANCING_ON, vertex programs) over every pass"""
    keywords = tree["m_ParsedForm"].get("m_KeywordNames") or []
    total = stereo = dots = 0
    for subshader in tree["m_ParsedForm"]["m_SubShaders"]:
        for shader_pass in subshader["m_Passes"]:
            for tier in shader_pass["progVertex"]["m_PlayerSubPrograms"]:
                for program in tier:
                    total += 1
                    names = [keywords[i] for i in program.get("m_KeywordIndices", []) if i < len(keywords)]
                    stereo += any("STEREO" in k for k in names)
                    dots += "DOTS_INSTANCING_ON" in names
    return stereo, dots, total


def main() -> int:
    apk = zipfile.ZipFile(sys.argv[1])
    found: dict[str, tuple[int, int, int]] = {}
    files = list(serialized_files(apk).values())
    # Unity's built-in shaders (UI/Default, Legacy Shaders/..., Hidden/...)
    files += [[n] for n in apk.namelist() if n.startswith("assets/bin/Data/Resources/")]
    for parts in files:
        try:
            env = UnityPy.load(b"".join(apk.read(p) for p in parts))
        except Exception:  # noqa: BLE001 - files that hold no serialized objects
            continue
        for obj in env.objects:
            if obj.type.name != "Shader":
                continue
            try:
                tree = obj.read_typetree()
            except Exception:  # noqa: BLE001
                continue
            name = tree["m_ParsedForm"]["m_Name"]
            counts = shader_stereo(tree)
            if name not in found or counts[0] > found[name][0]:
                found[name] = counts
    for name, (stereo, dots, total) in sorted(found.items()):
        print(f"{stereo}\t{dots}\t{total}\t{name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
