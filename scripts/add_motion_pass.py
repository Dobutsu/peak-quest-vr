#!/usr/bin/env python3
"""The XRMotionVectors pass (Application SpaceWarp) for the rewritten shaders.

    scripts/add_motion_pass.py [--check] [unity-tools/Shaders/<name>.shader ...]

URP's XRDepthMotionPass draws the opaques that have a pass with LightMode XRMotionVectors into the runtime's motion
vector and depth textures; SpaceWarp makes every other frame from them. Every shader of unity-tools/Shaders whose
queue is Geometry or AlphaTest gets the pass (unity-tools/Shaders/PeakQuestMotion.hlsl), at the end of its first
SubShader, with the Cull of its DepthOnly pass. A shader that has it already is left alone; --check only lists
what would change. port_shader.py's output goes through add_pass() too.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MARK = '"LightMode" = "XRMotionVectors"'
QUEUES = ("Geometry", "AlphaTest")
# Drawn on the screen, not in the world: no motion of their own
SKIP = ("GD/ScreenVFX", "Screenspace")

PASS = """
		// Application SpaceWarp's motion vectors and depth (scripts/add_motion_pass.py, PeakQuestMotion.hlsl)
		Pass
		{
			Name "XRMotionVectors"
			Tags { "LightMode" = "XRMotionVectors" }
			ZWrite On
			ColorMask RGBA
{cull}			Stencil
			{
				WriteMask 1
				Ref 1
				Comp Always
				Pass Replace
			}

			HLSLPROGRAM
			#pragma vertex PeakQuestMotionVert
			#pragma fragment PeakQuestMotionFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
{includes}			#include "PeakQuestMotion.hlsl"
			ENDHLSL
		}
"""


def block_end(text: str, start: int) -> int:
    """Index of the brace closing the block whose opening brace is the first one at or after start."""
    i = text.index("{", start)
    depth = 0
    in_program = False
    while i < len(text):
        # braces inside HLSL count too: they balance
        c = text[i]
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return i
        elif c == '"':
            i = text.index('"', i + 1)
        elif text.startswith("//", i):
            i = text.index("\n", i)
        i += 1
    raise ValueError("unbalanced braces")


def add_pass(text: str) -> str | None:
    """The shader's text with the pass, or None when it needs none (transparent, no SubShader) or has it."""
    if MARK in text:
        return None
    queue = re.search(r'"Queue"\s*=\s*"(\w+)', text)
    if not queue or queue[1] not in QUEUES:
        return None
    name = re.search(r'Shader\s+"([^"]+)"', text)
    if name and name[1] in SKIP:
        return None
    sub = re.search(r"^\s*SubShader\b", text, re.M)
    if not sub:
        return None
    end = block_end(text, sub.end())
    body = text[sub.end():end]
    cull = ""
    depth = re.search(r'Name\s+"DepthOnly"(.*?)HLSLPROGRAM', body, re.S)
    if depth:
        line = re.search(r"^\s*(Cull\s+\S+)", depth[1], re.M)
        if line:
            cull = f"\t\t\t{line[1]}\n"
    # Shaders whose material CBUFFER lives in a shared include (the foliage family): the pass must declare the same
    # CBUFFER, or the SRP Batcher (and with it the GPU Resident Drawer) refuses the material
    includes = ""
    if "CBUFFER_START(UnityPerMaterial)" not in text:
        program = re.search(r'Name\s+"DepthOnly".*?HLSLPROGRAM(.*?)ENDHLSL', body, re.S)
        shared = re.findall(r'#include "(PeakQuest\w+\.hlsl)"', program[1]) if program else []
        if not shared:
            raise ValueError("no material CBUFFER and no shared include in the DepthOnly pass")
        # the include's CBUFFER depends on the pass's defines (FOLIAGE_GD...): the DepthOnly pass's own
        for define in re.findall(r"^\s*(#define\s+\w+.*)$", program[1], re.M):
            includes += f"\t\t\t{define.strip()}\n"
        includes += f'\t\t\t#include "{shared[0]}"\n'
    # before the SubShader's closing brace, which stands on its own line
    line_start = text.rfind("\n", 0, end) + 1
    return text[:line_start].rstrip("\n") + "\n" + PASS.replace("{cull}", cull).replace("{includes}", includes) + text[line_start:]


def main() -> None:
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    check = "--check" in sys.argv
    files = [Path(a) for a in args] or sorted((ROOT / "unity-tools/Shaders").glob("*.shader"))
    changed = 0
    for path in files:
        text = path.read_text()
        new = add_pass(text)
        if new is None:
            continue
        changed += 1
        print(("would add: " if check else "added: ") + path.name)
        if not check:
            path.write_text(new, encoding="utf-8", newline="\n")
    print(f"{changed} shader(s)")


if __name__ == "__main__":
    main()
