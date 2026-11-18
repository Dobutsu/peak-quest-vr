"""Shaders still dummies in the project (not rewritten in unity-tools/Shaders), by how many exported materials use them.

The materials are the APK's (the export's Assets); level bundles carry their own, so a count of 0 does not mean
unused. Usage: python3 scripts/dummy_shaders.py [--project work/project]
"""

import argparse
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, default=ROOT / "work" / "project")
    assets = parser.parse_args().project / "Assets"

    uses: Counter[str] = Counter()
    for material in assets.rglob("*.mat"):
        match = re.search(r"m_Shader: \{fileID: \d+, guid: ([0-9a-f]+)", material.read_text(errors="replace"))
        if match:
            uses[match[1]] += 1

    rows = []
    for shader in (assets / "Shader").glob("*.shader"):
        text = shader.read_text(errors="replace")
        if "DummyShaderTextExporter" not in text:
            continue
        guid = re.search(r"guid: ([0-9a-f]+)", Path(str(shader) + ".meta").read_text())[1]
        name = re.match(r'Shader "(.+)"', text)[1]
        rows.append((uses[guid], name))
    for count, name in sorted(rows, key=lambda r: (-r[0], r[1])):
        print(f"{count:4d} {name}")


if __name__ == "__main__":
    main()
