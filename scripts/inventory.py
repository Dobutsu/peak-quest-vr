"""Inventory of a PEAK install: shaders, materials per shader, and the components that matter for an Android/Quest port.

Usage: <venv>/bin/python -I scripts/inventory.py work/game [--json out.json]
Reads only; never writes into the game directory.
"""

import argparse
import collections
import json
from pathlib import Path

import UnityPy

DATA_DIR = "PEAK_Data"

# Shaders that ship with the engine or URP and are rebuilt from source for Android
BUILTIN_PREFIXES = (
    "Hidden/", "Legacy Shaders/", "Mobile/", "Nature/", "Particles/", "Skybox/", "Sprites/", "UI/", "Unlit/",
    "GUI/", "TextMeshPro/", "Universal Render Pipeline/", "Shader Graphs/",
)

# Components worth counting per scene file
COUNTED = (
    "MeshRenderer", "SkinnedMeshRenderer", "LODGroup", "ParticleSystem", "Light", "ReflectionProbe", "Terrain",
    "VisualEffect", "Camera",
)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("game", type=Path)
    parser.add_argument("--json", type=Path)
    args = parser.parse_args()

    data = args.game / DATA_DIR
    env = UnityPy.load(str(data / "data.unity3d"))

    shaders: dict[int, str] = {}
    materials_per_shader: collections.Counter[str] = collections.Counter()
    keywords_per_shader: dict[str, set[str]] = collections.defaultdict(set)
    scenes: dict[str, dict[str, int]] = {}
    mono_scripts: collections.Counter[str] = collections.Counter()

    for name, file in list(env.files.values())[0].files.items():
        objects = getattr(file, "objects", None)
        if not objects:
            continue
        counts = collections.Counter(o.type.name for o in objects.values())
        if name.startswith("level"):
            scenes[name] = {k: counts[k] for k in COUNTED if counts[k]}
        for obj in objects.values():
            if obj.type.name == "Shader":
                shaders[(id(file), obj.path_id)] = obj.read().m_ParsedForm.m_Name

    for obj in env.objects:
        if obj.type.name != "Material":
            continue
        material = obj.read()
        try:
            shader = material.m_Shader.read().m_ParsedForm.m_Name
        except Exception:
            shader = "<missing>"
        materials_per_shader[shader] += 1
        keywords_per_shader[shader].update(getattr(material, "m_ValidKeywords", []) or [])

    custom = {s: n for s, n in materials_per_shader.items() if not s.startswith(BUILTIN_PREFIXES)}
    print(f"shaders: {len(set(shaders.values()))}, materials: {sum(materials_per_shader.values())}")
    print(f"custom shaders used by materials: {len(custom)}")
    for shader, n in sorted(custom.items(), key=lambda kv: -kv[1]):
        print(f"  {n:6}  {shader}")
    print("built-in/URP shaders used by materials:")
    for shader, n in sorted(materials_per_shader.items(), key=lambda kv: -kv[1]):
        if shader not in custom:
            print(f"  {n:6}  {shader}")

    if args.json:
        args.json.write_text(json.dumps({
            "shaders": sorted(set(shaders.values())),
            "materialsPerShader": dict(materials_per_shader),
            "keywordsPerShader": {k: sorted(v) for k, v in keywords_per_shader.items()},
            "scenes": scenes,
        }, indent=2))


if __name__ == "__main__":
    main()
