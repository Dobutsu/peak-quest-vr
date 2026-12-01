# What the kit carries and where its source is

The kit is everything the PEAK Quest Builder adds to the player's own copy of PEAK to make the Quest build. It
contains no part of the game.

| Part | What it is | License | Source |
|---|---|---|---|
| scripts/, unity-tools/, patches/urp/ | The port's pipeline scripts, Unity tooling and URP's patches | GPL-3.0 | this repository |
| prebuilt/peakvr/com.andrey04o.PeakVR.dll | PeakVR (upstream v2.0.0, fbcac58) with the port's patches (patches/peakvr) | GPL-3.0 (licenses/GPL-3.0.txt) | https://github.com/Andrey04o/PeakVR (external/PeakVR) + patches/peakvr in this repository |
| prebuilt/standalone/PeakVR.Standalone.dll | The Android platform overrides baked into the game's code | GPL-3.0 | tools/PeakVR.Standalone in this repository |
| prebuilt/bootstrap/PeakVR.Bootstrap.dll | Starts PeakVR without BepInEx's chainloader; the Steam login menu | GPL-3.0 | tools/PeakVR.Bootstrap in this repository |
| prebuilt/steam/com.rlabrecque.steamworks.net.dll | SteamShim: the Steamworks.NET API the game uses, backed by SteamKit2 | GPL-3.0 | tools/SteamShim in this repository |
| prebuilt/steam/SteamKit2.dll | SteamKit2 2.5.0 | LGPL-2.1 (licenses/LGPL-2.1.txt) | https://github.com/SteamRE/SteamKit |
| prebuilt/steam/protobuf-net*.dll | protobuf-net | Apache-2.0 (licenses/Apache-2.0.txt) | https://github.com/protobuf-net/protobuf-net |
| prebuilt/steam/System.Collections.Immutable.dll | .NET library | MIT (licenses/MIT-dotnet.txt) | https://github.com/dotnet/runtime |
| prebuilt/android/libopus_egpv.so | libopus 1.5.2 for Android arm64 | BSD-3-Clause (licenses/opus-BSD-3-Clause.txt) | https://opus-codec.org (scripts/build-opus-android.sh) |
| prebuilt/shadertools/<rid>/spirv-cross | SPIRV-Cross (commit 300681bb), for Windows x64 and Apple Silicon | Apache-2.0 (licenses/SPIRV-Cross-Apache-2.0.txt) | https://github.com/KhronosGroup/SPIRV-Cross (tools/ShaderTools/build.sh) |
| prebuilt/shadertools/<rid>/smolv-decode | smol-v (commit 55000efe) with a decoder front end and a one-line bound check | MIT (licenses/smol-v-MIT.txt) | https://github.com/aras-p/smol-v (tools/SmolvDecode, tools/ShaderTools/build.sh) |

Downloaded by the builder at build time from their publishers (pinned by SHA-256 in kit.json): AssetRipper, uv and
Python with the packages in python/requirements.lock, the PeakVR 1.6.0 release (its RuntimeDeps and asset bundle),
BepInExPack_PEAK, the NuGet packages BepInEx.BaseLib, BepInEx.Core, PEAKLib.Core, PEAKLib.UI and MonoDetour, and
Unity packages from packages.unity.com. Unity itself is installed by Unity's command line (Unity CLI, pinned in kit.json) under Unity's terms.
