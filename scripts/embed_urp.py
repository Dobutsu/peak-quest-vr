"""URP embedded in the Unity project with the port's hooks (patches/urp/*.patch), for the players' builder.

Unity 6000.3.15f1 ships URP among its built-in packages, so the package comes from the editor itself
(PackageManager/BuiltInPackages/com.unity.render-pipelines.universal): the project needs no first opening.
scripts/embed-urp.sh does the same for our own builds from Library/PackageCache.
Unity takes a package in Packages/ over the one the manifest names.
  0001-directional-slice-override  ShadowUtils.directionalSliceOverride (QuestShadowAnchor: shadows around the player)

Usage: <venv>/bin/python scripts/embed_urp.py <unity project>
"""

import re
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent / "lib"))
from paths import builtin_packages  # noqa: E402

PACKAGE = "com.unity.render-pipelines.universal"
PATCHES = Path(__file__).resolve().parent.parent / "patches" / "urp"
HUNK = re.compile(r"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@")


def apply(text: str, patch: str, name: str) -> str:
    """One file's unified diff applied to its text; context must match exactly (offsets are allowed)"""
    lines = text.split("\n")
    hunks, current = [], None
    for line in patch.rstrip("\n").split("\n"):
        if m := HUNK.match(line):
            current = (int(m[1]), [])
            hunks.append(current)
        elif current is not None and line[:1] in (" ", "-", "+"):
            current[1].append(line)
        elif current is not None and line == "":
            current[1].append(" ")
    offset = 0
    for start, body in hunks:
        old = [l[1:] for l in body if l[0] in " -"]
        new = [l[1:] for l in body if l[0] in " +"]
        at = start - 1 + offset
        found = next((i for d in range(0, 200) for i in (at - d, at + d)
                      if 0 <= i <= len(lines) - len(old) and lines[i:i + len(old)] == old), None)
        if found is None:
            raise SystemExit(f"{name}: a hunk at line {start} does not apply")
        lines[found:found + len(old)] = new
        offset = found - (start - 1) + len(new) - len(old)
    return "\n".join(lines)


def file_patches(patch: Path) -> dict[str, str]:
    """{path inside the package: its part of the diff}"""
    parts, path, body = {}, None, []
    for line in patch.read_text().split("\n"):
        if line.startswith("diff ") or line.startswith("--- "):
            continue
        if line.startswith("+++ "):
            if path:
                parts[path] = "\n".join(body)
            path, body = line[4:].split("\t")[0].split("/", 1)[1], []
        elif path:
            body.append(line)
    if path:
        parts[path] = "\n".join(body)
    return parts


def main() -> int:
    project = Path(sys.argv[1])
    source = builtin_packages() / PACKAGE
    if not source.is_dir():
        print(f"{source} missing: not Unity 6000.3's editor?", file=sys.stderr)
        return 1
    target = project / "Packages" / PACKAGE
    if target.exists():
        shutil.rmtree(target)
    shutil.copytree(source, target)
    for patch in sorted(PATCHES.glob("*.patch")):
        for rel, diff in file_patches(patch).items():
            path = target / rel
            patched = apply(path.read_text(encoding="utf-8"), diff, f"{patch.name}: {rel}")
            path.write_text(patched, encoding="utf-8", newline="")
        print(f"applied {patch.name}")
    print(f"embedded {PACKAGE} from {source}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
