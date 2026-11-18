"""The game's own compiled shaders in the Quest APK, in place of the export's dummies.

AssetRipper's free build exports PEAK's shaders as dummies (white). But every shader the game ships carries Vulkan
programs next to the DX11 ones, and the Quest runs them: the level bundles (scripts/transcode_levels.py) draw with
them unchanged. This does the same for the APK after Unity has built it: every Shader object built from a dummy (a
.shader file of the export in the project's Assets, not a package's, and not one rewritten for the Quest: Assets/PeakQuest/Resources/PeakQuestRewritten.txt)
gets the game's object data, with
  - only the Vulkan programs kept (the DX11 half of the blob dropped);
  - its dependencies (the fallback shader) pointed at the same-named shader in the APK, or dropped if that one is in
    a file this one does not reference.
The data files are rewritten in place (re-split in 1 MB parts as Unity writes them for Android), then the APK is
aligned and signed again with the debug key Unity uses.

Usage: <venv>/bin/python -I scripts/apk_shaders.py <in.apk> <out.apk> [--data <PEAK_Data>] [--project <dir>]
"""

import argparse
import os
import re
import subprocess
import sys
import zipfile
from pathlib import Path

import UnityPy

ROOT = Path(__file__).resolve().parent.parent
ORIGINAL_PREFIX = "PeakQuestOriginal/"
sys.path.insert(0, str(Path(__file__).parent / "lib"))
from paths import GAME, WORK, android_player  # noqa: E402

ANDROID = android_player()
EXE = ".exe" if os.name == "nt" else ""
DATA = "assets/bin/Data/"
SPLIT = 1024 * 1024
VULKAN = 18


def serialized_files(apk: zipfile.ZipFile) -> dict[str, list[str]]:
    """{data file name: its zip entries in order} for the files that can hold shaders (split ones and per-asset ones)"""
    files: dict[str, list[tuple[int, str]]] = {}
    for name in apk.namelist():
        if not name.startswith(DATA) or "/" in name[len(DATA):]:
            continue
        base = name[len(DATA):]
        split = re.fullmatch(r"(.+)\.split(\d+)", base)
        if split:
            files.setdefault(split[1], []).append((int(split[2]), name))
        elif re.fullmatch(r"[0-9a-f]{32}|level\d+|globalgamemanagers", base):
            files[base] = [(0, name)]
    return {base: [n for _, n in sorted(parts)] for base, parts in files.items()}


def shader_name(tree: dict) -> str:
    return tree["m_ParsedForm"]["m_Name"]


def vulkan_only(tree: dict) -> dict:
    """The shader with only the Vulkan platform's blob"""
    i = list(tree["platforms"]).index(VULKAN)
    blob = bytes(tree["compressedBlob"])
    offsets, lengths = tree["offsets"][i], tree["compressedLengths"][i]
    segments = [blob[o:o + n] for o, n in zip(offsets, lengths)]
    new_offsets, position = [], 0
    for segment in segments:
        new_offsets.append(position)
        position += len(segment)
    tree["platforms"] = [VULKAN]
    tree["offsets"] = [new_offsets]
    tree["compressedLengths"] = [lengths]
    tree["decompressedLengths"] = [tree["decompressedLengths"][i]]
    tree["compressedBlob"] = b"".join(segments)
    return tree


def shader_names(paths) -> set[str]:
    names = set()
    for path in paths:
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in f:
                match = re.match(r'Shader "(.+)"', line)
                if match:
                    names.add(match[1])
                    break
    return names


# Shaders in Assets that come from a package's source, not from the export (scripts/package_swap.py unpacks TMP's
# from "TMP Essential Resources"): Unity compiled them with stereo support, the game's programs have none
PACKAGE_SHADER_DIRS = ("TextMesh Pro",)


def exported_shaders(project: Path) -> set[str]:
    """Names of the shaders AssetRipper exported (as dummies) into the project, less those rewritten for the Quest
    (PeakQuestRewritten.txt: Unity compiled them, with stereo support) and those from a package's source. Until
    2026-11-01 TMP's were swapped for the game's programs too: no stereo variants, and in single pass every text
    stood elsewhere in the right eye"""
    assets = project / "Assets"
    exported = [p for p in assets.rglob("*.shader") if p.relative_to(assets).parts[0] not in PACKAGE_SHADER_DIRS]
    # The project's list of them (make-project.sh, the builder's project step): unity-tools/Shaders holds only the
    # hand-written ones, the ported ones are generated per build, and the kit has neither folder at ROOT
    listed = assets / "PeakQuest" / "Resources" / "PeakQuestRewritten.txt"
    if not listed.is_file():
        sys.exit(f"apk_shaders: {listed} is missing: the rewritten shaders would be replaced by the game's programs")
    rewritten = {line.strip() for line in listed.read_text(encoding="utf-8").splitlines() if line.strip()}
    return shader_names(exported) - rewritten


def game_shaders(data: Path) -> dict[str, tuple[dict, list[str]]]:
    """{name: (typetree, names of its dependencies)} of every shader in the game's own data files"""
    shaders = {}
    for path in sorted(data.iterdir()):
        if not re.fullmatch(r"(sharedassets\d+|resources|globalgamemanagers)\.assets|level\d+|globalgamemanagers", path.name):
            continue
        env = UnityPy.load(str(path))
        for obj in env.objects:
            if obj.type.name != "Shader":
                continue
            shader = obj.read()
            deps = []
            for dep in shader.m_Dependencies:
                try:
                    deps.append(dep.deref_parse_as_object().m_ParsedForm.m_Name)
                except Exception:
                    deps.append(None)
            shaders.setdefault(shader_name(obj.read_typetree()), (obj.read_typetree(), deps))
    return shaders


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("--data", type=Path, default=GAME / "PEAK_Data")
    parser.add_argument("--project", type=Path, default=WORK / "project")
    args = parser.parse_args()

    dummies = exported_shaders(args.project)
    game = game_shaders(args.data)
    print(f"{len(game)} shaders in the game's data, {len(dummies)} exported as dummies")

    apk = zipfile.ZipFile(args.source)
    files = serialized_files(apk)
    loaded = {}
    where = {}  # shader name -> (data file, path id)
    for base, parts in files.items():
        raw = b"".join(apk.read(p) for p in parts)
        try:
            env = UnityPy.load(raw)
        except Exception:
            continue
        shaders = [obj for obj in env.objects if obj.type.name == "Shader"]
        if not shaders:
            continue
        loaded[base] = env
        for obj in shaders:
            where.setdefault(shader_name(obj.read_typetree()), (base, obj.path_id))

    replaced, dropped, changed = 0, 0, set()
    for base, env in loaded.items():
        sf = next(iter(env.files.values()))
        externals = [Path(e.path).name for e in sf.externals]
        for obj in env.objects:
            if obj.type.name != "Shader":
                continue
            name = shader_name(obj.read_typetree())
            # The originals of the rewritten shaders ride along under another name, for A/B checks on the headset
            # (make-project.sh, QuestPerformance.Original)
            source = name[len(ORIGINAL_PREFIX):] if name.startswith(ORIGINAL_PREFIX) else name
            if source not in game or (name not in dummies and source == name):
                continue
            tree, deps = game[source]
            tree = vulkan_only(dict(tree))
            if source != name:
                tree["m_ParsedForm"] = dict(tree["m_ParsedForm"], m_Name=name)
            pointers = []
            for dep in deps:
                target = where.get(dep)
                if target is None:
                    dropped += 1
                elif target[0] == base:
                    pointers.append({"m_FileID": 0, "m_PathID": target[1]})
                elif target[0] in externals:
                    pointers.append({"m_FileID": externals.index(target[0]) + 1, "m_PathID": target[1]})
                else:
                    dropped += 1
            tree["m_Dependencies"] = pointers
            tree["m_NonModifiableTextures"] = []
            obj.save_typetree(tree)
            replaced += 1
            changed.add(base)
    print(f"{replaced} dummy shaders replaced in {len(changed)} data files, {dropped} dependencies dropped")

    rewritten = {}
    for base in changed:
        data = next(iter(loaded[base].files.values())).save()
        if len(files[base]) > 1 or files[base][0].endswith(".split0"):
            for k in range(0, max(1, -(-len(data) // SPLIT))):
                rewritten[f"{DATA}{base}.split{k}"] = data[k * SPLIT:(k + 1) * SPLIT]
        else:
            rewritten[files[base][0]] = data
    stale = {p for base in changed for p in files[base]}

    unsigned = args.target.with_suffix(".unsigned.apk")
    with zipfile.ZipFile(unsigned, "w") as out:
        for info in apk.infolist():
            if info.filename in stale or info.filename.startswith("META-INF/"):
                continue
            out.writestr(info, apk.read(info.filename), compress_type=info.compress_type)
        for name, data in rewritten.items():
            out.writestr(zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0)), data, compress_type=zipfile.ZIP_DEFLATED)
    aligned = args.target.with_suffix(".aligned.apk")
    # The newest build-tools of the editor's SDK (36.0.0 in 6000.3.15f1)
    build_tools = sorted((ANDROID / "SDK" / "build-tools").iterdir(), key=lambda d: [int(x) for x in re.findall(r"\d+", d.name)])[-1]
    subprocess.run([build_tools / f"zipalign{EXE}", "-f", "-p", "4", unsigned, aligned], check=True)
    # The debug key Unity signed the APK with (it makes one there on the first build)
    keystore = Path.home() / ".android" / "debug.keystore"
    apksigner = build_tools / ("apksigner.bat" if os.name == "nt" else "apksigner")
    subprocess.run([apksigner, "sign", "--ks", keystore, "--ks-pass", "pass:android",
                    "--key-pass", "pass:android", "--ks-key-alias", "androiddebugkey", "--out", args.target, aligned],
                   check=True, env={**os.environ, "JAVA_HOME": str(ANDROID / "OpenJDK")})
    os.remove(unsigned)
    os.remove(aligned)
    print(f"{args.target}: {args.target.stat().st_size / 2**20:.0f} MB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
