"""Where the pipeline's inputs and outputs live.

The defaults fit this checkout on the Mac (work/ next to scripts/, Unity under /Applications/Unity/Hub). The Quest
builder (builder/) runs the same scripts from its kit and points them elsewhere with environment variables:
  PEAKQUEST_WORK          working folder (default <repo>/work)
  PEAKQUEST_GAME          the PEAK install, the folder with "PEAK_Data" (default <work>/game)
  PEAKQUEST_UNITY_EDITOR  the Unity 6000.3.15f1 install: the folder with Unity.app (macOS) or Editor\\ (Windows)
  PEAKQUEST_TOOL          JSON list, the command that runs one of the builder's .NET tools: [<exe>, "--tool"]

Scripts write text with "\\n" line endings on every OS (newline="\\n"; Windows would write "\\r\\n"), and the builder
runs Python in UTF-8 mode, so a Windows build produces the same project as the Mac.
"""

import json
import os
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
WORK = Path(os.environ.get("PEAKQUEST_WORK") or ROOT / "work")
GAME = Path(os.environ.get("PEAKQUEST_GAME") or WORK / "game")
UNITY_EDITOR = Path(os.environ.get("PEAKQUEST_UNITY_EDITOR") or "/Applications/Unity/Hub/Editor/6000.3.15f1")

TOOL_PROJECTS = {"assembly-renamer": "AssemblyRenamer", "shim-maker": "ShimMaker"}


def unity_resources(editor: Path = UNITY_EDITOR) -> Path:
    """The editor's Resources folder: Unity.app/Contents/Resources (macOS) or Editor/Data/Resources (Windows).
    `editor` may also be the Unity.app bundle itself."""
    if editor.suffix == ".app":
        return editor / "Contents" / "Resources"
    mac = editor / "Unity.app" / "Contents" / "Resources"
    return mac if mac.is_dir() else editor / "Editor" / "Data" / "Resources"


def builtin_packages(editor: Path = UNITY_EDITOR) -> Path:
    """Packages that ship inside the editor (com.unity.ugui, ...)"""
    return unity_resources(editor) / "PackageManager" / "BuiltInPackages"


def android_player(editor: Path = UNITY_EDITOR) -> Path:
    """The editor's Android player: its SDK (build-tools, platform-tools) and OpenJDK"""
    if editor.suffix == ".app":
        editor = editor.parent
    mac = editor / "PlaybackEngines" / "AndroidPlayer"
    return mac if mac.is_dir() else editor / "Editor" / "Data" / "PlaybackEngines" / "AndroidPlayer"


def run_tool(name: str, args: list[str]) -> None:
    """Run one of the .NET tools: through the builder when it set PEAKQUEST_TOOL, otherwise built from tools/<Name>
    with the dotnet SDK of this checkout"""
    command = os.environ.get("PEAKQUEST_TOOL")
    if command:
        subprocess.run([*json.loads(command), name, *args], check=True)
        return
    project = TOOL_PROJECTS[name]
    dotnet = Path.home() / ".dotnet" / "dotnet"
    tool = ROOT / "tools" / project
    subprocess.run([dotnet, "build", "-c", "Release", "-v", "quiet", "-nologo", tool], check=True, capture_output=True)
    subprocess.run([dotnet, tool / "bin" / "Release" / "net8.0" / f"{project}.dll", *args], check=True)
