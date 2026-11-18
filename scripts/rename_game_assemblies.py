"""Give the game's Assembly-CSharp(-firstpass) DLLs non-reserved names inside the Unity project.

Unity reserves Assembly-CSharp* for the assemblies it compiles from loose scripts; the player build then treats every
script class from a precompiled DLL with such a name as missing and ships those objects' data unreadable (seen in the
Lethal Company port: "sharedassets0.assets is corrupted! [Position out of bounds!]"). Renaming keeps every scene/prefab
reference (they point at the DLL's GUID + class hash), but these name the assembly as text and are rewritten too:
  - assembly references in the other DLLs (tools/AssemblyRenamer)
  - UnityEvent targets: m_TargetAssemblyTypeName: <Type>, Assembly-CSharp
  - [SerializeReference] types: type: {class: X, ns: Y, asm: Assembly-CSharp} (~76k, the mountain's prop spawners)
  - Odin Serializer's binary data (SerializedBytes, hex): type names such as "Item, Assembly-CSharp" are length-prefixed
    UTF-16 or 8-bit strings, rewritten with the new length (ItemDatabase's item lookup)
Usage: python scripts/rename_game_assemblies.py <unity project> [extra dlls referencing the game...]
"""

import re
import struct
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent / "lib"))
from paths import GAME, run_tool  # noqa: E402

NAMES = {
    "Assembly-CSharp-firstpass": "PEAK.Game.FirstPass",
    "Assembly-CSharp": "PEAK.Game",
}

# Longest name first so "-firstpass" is not caught by the shorter one
OLD = "(Assembly-CSharp-firstpass|Assembly-CSharp)"
EVENT_RE = re.compile(rf"(m_TargetAssemblyTypeName: [^,\n]+, ){OLD}\b")
MANAGED_REF_RE = re.compile(rf"(\basm: ){OLD}(?=\}})")
ODIN_BYTES_RE = re.compile(r"^(\s*SerializedBytes: )([0-9a-f]+)$", re.M)


def rename_dlls(dlls: list[Path]) -> None:
    args = [a for old, new in NAMES.items() for a in ("--map", f"{old}={new}")]
    args += ["--search", str(GAME / "PEAK_Data" / "Managed")]
    run_tool("assembly-renamer", [*args, *map(str, dlls)])


def rename_in_odin_bytes(data: bytes) -> tuple[bytes, int]:
    """Odin's binary format writes a string as <0|1: 8- or 16-bit chars><int32 char count><chars>. Rewrite every
    string that names one of the assemblies; anything that does not parse back exactly is left alone."""
    out, i, count = bytearray(), 0, 0
    while i < len(data):
        replaced = False
        if data[i] in (0, 1) and i + 5 <= len(data):
            wide = data[i] == 1
            length = struct.unpack_from("<i", data, i + 1)[0]
            end = i + 5 + length * (2 if wide else 1)
            if 0 < length < 4096 and end <= len(data):
                raw = data[i + 5:end]
                try:
                    text = raw.decode("utf-16-le" if wide else "latin-1")
                except UnicodeDecodeError:
                    text = ""
                if "Assembly-CSharp" in text and text.isprintable():
                    new = re.sub(rf", ?{OLD}\b", lambda m: m.group(0).replace(m.group(1), NAMES[m.group(1)]), text)
                    if new != text:
                        out += bytes([data[i]]) + struct.pack("<i", len(new)) + new.encode("utf-16-le" if wide else "latin-1")
                        i, count, replaced = end, count + 1, True
        if not replaced:
            out.append(data[i])
            i += 1
    return bytes(out), count


def main() -> int:
    project = Path(sys.argv[1])
    plugins = project / "Assets" / "Plugins"
    extra = [Path(p) for p in sys.argv[2:]]

    # .meta files travel with the renamed DLLs so the GUID (and every reference to it) stays the same
    metas = {old: plugins / f"{old}.dll.meta" for old in NAMES}
    rename_dlls(sorted(plugins.glob("*.dll")) + extra)
    for old, meta in metas.items():
        if meta.exists():
            meta.rename(plugins / f"{NAMES[old]}.dll.meta")

    touched, odin_strings = 0, 0
    for path in (project / "Assets").rglob("*"):
        if path.suffix not in (".unity", ".prefab", ".asset", ".controller", ".playable") or not path.is_file():
            continue
        text = path.read_text(errors="surrogateescape")
        if "Assembly-CSharp" not in text:
            continue
        updated = EVENT_RE.sub(lambda m: m.group(1) + NAMES[m.group(2)], text)
        updated = MANAGED_REF_RE.sub(lambda m: m.group(1) + NAMES[m.group(2)], updated)

        def odin(m: re.Match) -> str:
            nonlocal odin_strings
            data, n = rename_in_odin_bytes(bytes.fromhex(m.group(2)))
            odin_strings += n
            return m.group(1) + data.hex()

        updated = ODIN_BYTES_RE.sub(odin, updated)
        if updated != text:
            path.write_text(updated, errors="surrogateescape", newline="\n")
            touched += 1

    print(f"renamed {', '.join(f'{o} -> {n}' for o, n in NAMES.items())}; {touched} asset files updated, "
          f"{odin_strings} Odin type names")
    return 0


if __name__ == "__main__":
    sys.exit(main())
