"""Give the export's texture arrays and 3D textures back their layout.

AssetRipper writes a Texture2DArray or Texture3D as one PNG with the slices stacked top to bottom, and an importer .meta
with textureShape 4 (2D array) or 8 (3D) but flipbookRows/flipbookColumns 0, the default 2048 max size and no mipmaps:
Unity then imports the whole strip squeezed to 2048 pixels high instead of the slices. The badges on the scouts' sash
(Badge Atlas, 64 slices of 128x128, read by GD/CharacterBadges) came out broken in the first online game (02.11).
Layouts as the game has them (read from its assets with UnityPy).
Usage: python scripts/fix_texture_arrays.py <unity project>
"""

import re
import sys
from pathlib import Path

# path in Assets -> (slices, mipmaps in the game)
TEXTURES = {
    "Texture2DArray/Badge Atlas.png": (64, False),
    "Texture2DArray/departures Board@4x.png": (8, True),
}
# Left out: Texture3D/3D_Perlin.png (256^3, a 256x65536 strip): beyond Unity's 16384 import limit, and 64 MB as a 3D
# texture on the Quest


def fix(meta: Path, slices: int, mipmaps: bool) -> None:
    text = meta.read_text()
    new = re.sub(r"(?m)^(\s*flipbookRows: )\d+$", rf"\g<1>{slices}", text)
    new = re.sub(r"(?m)^(\s*flipbookColumns: )\d+$", r"\g<1>1", new)
    # The limit applies to the stacked source (Badge Atlas: 8192 high)
    new = re.sub(r"(?m)^(\s*maxTextureSize: )\d+$", r"\g<1>8192", new)
    new = re.sub(r"(?m)^(\s*enableMipMap: )\d+$", rf"\g<1>{int(mipmaps)}", new)
    if new == text:
        raise SystemExit(f"{meta}: nothing to change (already fixed, or the importer format changed)")
    meta.write_text(new, newline="\n")
    print(f"{meta.name}: {slices} slices, mipmaps {'on' if mipmaps else 'off'}")


def main() -> None:
    assets = Path(sys.argv[1]) / "Assets"
    for path, (slices, mipmaps) in TEXTURES.items():
        fix(assets / (path + ".meta"), slices, mipmaps)


if __name__ == "__main__":
    main()
