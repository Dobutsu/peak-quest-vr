# PeakVR 1.6.0 on Android: what has to change

A survey of `external/PeakVR` for the standalone Quest build (no BepInEx, no Windows, Unity OpenXR with the Meta
loader). First draft by Antigravity (Gemini) on 2026-10-22, spot-checked by hand (render mode, LOD bias, PatchAll).
Paths are relative to the repository root.

### 1. Windows / Desktop-Specific Features and Android Replacements

#### 1.1 `DllImport` (user32 / kernel32 / advapi32 / Shlwapi / XRSDKOpenVR / openvr_api)
* **user32.dll**
  * Citations:
    * `external/PeakVR/src/PeakVR/Native.cs:13-14`: `[DllImport("user32.dll", CharSet = CharSet.Unicode)] GetWindowText`
    * `external/PeakVR/src/PeakVR/Native.cs:16-17`: `[DllImport("user32.dll", CharSet = CharSet.Unicode)] GetWindowTextLength`
    * `external/PeakVR/src/PeakVR/Native.cs:19-20`: `[DllImport("user32.dll")] EnumWindows`
    * `external/PeakVR/src/PeakVR/Native.cs:22-23`: `[DllImport("user32.dll")] GetWindowThreadProcessId`
    * `external/PeakVR/src/PeakVR/Native.cs:25-26`: `[DllImport("user32.dll")] BringWindowToTop`
    * `external/PeakVR/src/PeakVR/Native.cs:28-29`: `[DllImport("user32.dll")] ShowWindow`
    * `external/PeakVR/src/PeakVR/Native.cs:31-32`: `[DllImport("user32.dll")] GetForegroundWindow`
    * `external/PeakVR/src/PeakVR/Native.cs:34-35`: `[DllImport("user32.dll")] AttachThreadInput`
    * Used in `external/PeakVR/src/PeakVR/Native.cs:131-157` (`BringGameWindowToFront`).
  * Android Replacement: Remove entirely. Quest 3 runs fullscreen inside a single Android VR Activity managed by the Meta OS compositor. There are no Win32 window handles (`HWND`), desktop z-order layers, or window focus stealing.

* **kernel32.dll**
  * Citations:
    * `external/PeakVR/src/PeakVR/Native.cs:37-38`: `[DllImport("kernel32.dll")] GetCurrentProcessId`
    * `external/PeakVR/src/PeakVR/Native.cs:40-41`: `[DllImport("kernel32.dll")] GetCurrentThreadId`
    * `external/PeakVR/src/PeakVR/Native.cs:69-70`: `[DllImport("kernel32.dll", SetLastError = true)] GetCurrentProcess`
    * `external/PeakVR/src/PeakVR/Native.cs:79-83`: `[DllImport("kernel32.dll", SetLastError = true)] CloseHandle`
  * Android Replacement: Remove entirely. Used exclusively for Win32 window targeting and Windows process security tokens.

* **advapi32.dll**
  * Citations:
    * `external/PeakVR/src/PeakVR/Native.cs:45-47`: `[DllImport("Advapi32.dll", EntryPoint = "RegOpenKeyExA", CharSet = CharSet.Ansi)] RegOpenKeyEx`
    * `external/PeakVR/src/PeakVR/Native.cs:49-51`: `[DllImport("advapi32.dll", CharSet = CharSet.Ansi)] RegQueryValueEx`
    * `external/PeakVR/src/PeakVR/Native.cs:53-56`: `[DllImport("advapi32.dll", CharSet = CharSet.Ansi)] RegQueryInfoKey`
    * `external/PeakVR/src/PeakVR/Native.cs:58-60`: `[DllImport("advapi32.dll", EntryPoint = "RegEnumValueA", CharSet = CharSet.Ansi)] RegEnumValue`
    * `external/PeakVR/src/PeakVR/Native.cs:62-63`: `[DllImport("advapi32.dll")] RegCloseKey`
    * `external/PeakVR/src/PeakVR/Native.cs:72-73`: `[DllImport("advapi32.dll", SetLastError = true)] OpenProcessToken`
    * `external/PeakVR/src/PeakVR/Native.cs:75-77`: `[DllImport("advapi32.dll", SetLastError = true)] GetTokenInformation`
  * Android Replacement: Remove entirely. Android has no Windows registry or Windows process access tokens (`IsElevated`). OpenXR runtime initialization is handled directly by the Meta OpenXR Android loader.

* **Shlwapi.dll**
  * Citations:
    * `external/PeakVR/src/PeakVR/Native.cs:65-67`: `[DllImport("Shlwapi.dll", CharSet = CharSet.Ansi)] ShellMessageBox`
  * Android Replacement: Remove entirely. Use in-game Unity UI or Android native alerts via `AndroidJavaObject` / `AndroidJavaClass` (`android.app.AlertDialog` or Android Toast).

* **XRSDKOpenVR / openvr_api**
  * Citations:
    * `external/PeakVR/src/PeakVR/OpenVRBackend.cs:22-26`: `[DllImport("XRSDKOpenVR")] SetUserDefinedSettings`, `GetInitializationResult`
    * `external/PeakVR/src/PeakVR/ThirdParty/OpenVR/openvr_api.cs:4567-4587`: 11 `[DllImportAttribute("openvr_api")]` entries (`VR_InitInternal`, `VR_ShutdownInternal`, `VR_IsHmdPresent`, etc.)
    * `external/PeakVR/src/PeakVR/ThirdParty/OpenVR/OpenVRSettings.cs:160`: `[DllImport("XRSDKOpenVR")] SetUserDefinedSettings`
    * `external/PeakVR/src/PeakVR/ThirdParty/OpenVR/OpenVRLoader.cs:425-432`: `[DllImport("XRSDKOpenVR")] SetUserDefinedSettings`, `GetInitializationResult`, `GetMirrorTextureD3D11`
  * Android Replacement: Remove entirely. OpenVR is a Windows/SteamVR subsystem that does not exist on Android. Standalone Quest 3 uses `libopenxr_loader.so` and `libUnityOpenXR.so`.

---

#### 1.2 Windows Registry
* Citations:
  * `external/PeakVR/src/PeakVR/Native.cs:43`: `HKEY_LOCAL_MACHINE = new(0x80000002)`
  * `external/PeakVR/src/PeakVR/Native.cs:85-95`: `RegOpenSubKey`
  * `external/PeakVR/src/PeakVR/OpenXR.cs:62-68`: Enumerates runtimes from `SOFTWARE\Khronos\OpenXR\1\AvailableRuntimes`
  * `external/PeakVR/src/PeakVR/OpenXR.cs:124-138`: Reads `GetDefaultRuntimePath()` from `SOFTWARE\Khronos\OpenXR\1\ActiveRuntime`
  * `external/PeakVR/src/PeakVR/OpenXR.cs:141-160`: `EnumRuntimeFiles`
* Android Replacement: Remove runtime registry scanning entirely. Android has no registry. Unity's OpenXR package on Android links directly to the Meta OpenXR loader library packaged in the APK or provided by the Quest firmware.

---

#### 1.3 OpenVR / SteamVR Code Paths
* Citations:
  * `external/PeakVR/src/PeakVR/ThirdParty/OpenVR/`: Entire directory (`openvr_api.cs`, `OpenVRLoader.cs`, `OpenVRSettings.cs`, `OpenVREvents.cs`, `OpenVRHelpers.cs`, `DeviceLayouts.cs`).
  * `external/PeakVR/src/PeakVR/OpenVRBackend.cs:1-87`: `OpenVRBackend` class managing SteamVR fallback, checks `OpenVR.IsRuntimeInstalled`, `OpenVR.IsHmdPresent`, and sets `RotationOffset = Vector3(45f, 0f, 0f)`.
  * `external/PeakVR/src/PeakVR/OpenVRInput.cs:1-213`: Custom `OpenVRController` input device querying `Valve.VR.OpenVR.System` for controller state.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:169-175`: Calls `SteamAPI.Init()` and `SteamApps.GetAppInstallDir(new AppId_t(250820), ...)` to find `steamxr_win64.json`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:359-361`: `steamVrHasNoHeadset` and `openVRLoader` fields.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:415, 418`: `OpenVRInput.Stop()` and `OpenVRBackend.Active = false`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:437, 443`: Fallback branches to `InitializeOpenVR(...)`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:533-593`: `InitializeOpenVR(bool skipWithoutHeadset)`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:618-620`: Checks diagnostics report for `"Runtime Name: SteamVR"`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:642-646, 652-656`: Instantiates `OpenVRLoader` and calls `OpenVRBackend.Configure()`.
  * `external/PeakVR/src/PeakVR/VRSession.cs:17-18`: Logs `OpenVRBackend.Choice`.
  * `external/PeakVR/src/PeakVR/VRControls.cs:64, 68, 73`: Adds bindings for `<PeakVROpenVRController>` and branches on `OpenVRBackend.Active`.
  * `external/PeakVR/src/PeakVR/VRHands.cs:181` & `external/PeakVR/src/PeakVR/VRControllers.cs:32`: Applies `OpenVRBackend.RotationOffset`.
  * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:583` & `external/PeakVR/src/PeakVR/VRModeSwitch.cs:34`: OpenVR backend status display.
  * `external/PeakVR/src/PeakVR/Config.cs:86-90`: `OpenXRRuntime` fallback description referencing SteamVR.
  * `external/PeakVR/Preloader/Preload.cs:30-48, 96-116`: Copies `XRSDKOpenVR.dll`, `openvr_api.dll`, and writes `OPENVR_MANIFEST`.
* Android Replacement: Remove all OpenVR/SteamVR files and branches completely. Controller input on Quest 3 is driven exclusively through Unity's standard Input System OpenXR bindings (`<XRController>{LeftHand}`, `<XRController>{RightHand}`, or Oculus/Meta Quest Touch profiles).

---

#### 1.4 `Process` and `Environment` Usage
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:48-51`: `var args = Environment.GetCommandLineArgs();` checking for `--disable-vr` and `-vr-debugbuttons`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:178, 185`: `Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)` locating Virtual Desktop and Oculus PC json paths.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:600, 605`: `Environment.SetEnvironmentVariable("XR_RUNTIME_JSON", rt.Path)` and `null`.
  * `external/PeakVR/src/PeakVR/Native.cs:38, 70, 133, 166`: Windows process handles and PID queries.
* Android Replacement:
  * `Environment.GetCommandLineArgs()`: Android applications do not receive standard CLI argv. Read flags from a text config in `Application.persistentDataPath`, Unity `PlayerPrefs`, or Android Intent extras via `AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity").Call<AndroidJavaObject>("getIntent")`.
  * `SpecialFolder.ProgramFiles` and `XR_RUNTIME_JSON`: Delete runtime override paths. Meta Quest OpenXR runtime is fixed in OS firmware and cannot be redirected by environment variables.
  * Process APIs: Remove completely.

---

#### 1.5 File System Paths (BepInEx paths, `Info.Location`)
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:44`: `new LCVR.Config(Info.Location, base.Config)` using BepInEx `Info.Location`.
  * `external/PeakVR/src/PeakVR/Plugin.cs:318`: `Path.Combine(Path.GetDirectoryName(Info.Location)!, "RuntimeDeps")`.
  * `external/PeakVR/src/PeakVR/PeakAssets.cs:37`: `Path.Combine(Path.GetDirectoryName(Plugin.Config.AssemblyPath)!, "peakvr")`.
  * `external/PeakVR/src/PeakVR/AssetManager.cs:51, 53`: `Path.Combine(Path.GetDirectoryName(PeakVR.Plugin.Config.AssemblyPath)!, "lethalcompanyvr")`.
  * `external/PeakVR/Preloader/Preload.cs:66, 83`: `Paths.GameRootPath` (BepInEx path), `Assembly.GetExecutingAssembly().Location`.
  * `external/PeakVR/src/PeakVR/VRCanvasOwner.cs:118`: `BepInEx.Bootstrap.Chainloader.PluginInfos.Values`.
* Android Replacement:
  * Replace config paths with `Path.Combine(Application.persistentDataPath, "peakvr.cfg")` or Unity `PlayerPrefs`.
  * Replace bundle resolution with `Path.Combine(Application.streamingAssetsPath, "peakvr")`.
  * Remove `BepInEx.Bootstrap.Chainloader`; in a standalone Android build, all code is compiled directly into the game or loaded from `AppDomain.CurrentDomain.GetAssemblies()`.

---

#### 1.6 D3D11 / DirectX-Specific Rendering
* Citations:
  * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:57-64`: Checks `UnityEngine.SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12` and displays a tip suggesting `-force-d3d11`.
  * `external/PeakVR/src/PeakVR/XRMirror.cs:10-111`: Desktop mirror management (`XRMirrorViewBlitMode.LeftEye`, setting `XRSystem.s_MirrorViewMaterial` with `XRMirrorView` shader) to show the VR view on a PC monitor, re-asserted in `Plugin.cs:115-120` and `XRSessionMonitor.cs:65`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:658`: `OpenXRSettings.Instance.renderMode = OpenXRSettings.RenderMode.MultiPass`.
  * `external/PeakVR/src/PeakVR/OpenVRBackend.cs:59`: `stereoRenderingMode = (ushort)OpenVRSettings.StereoRenderingModes.MultiPass`.
  * `external/PeakVR/src/PeakVR/RenderDiagnostics.cs:137`: MultiPass per-eye rendering comments.
  * `external/PeakVR/src/PeakVR/VRRender.cs:183-193`: Disables HBAO due to URP XR PC path bugs.
* Android Replacement:
  * Remove D3D12/D3D11 graphics device checks; Android graphics device type is `GraphicsDeviceType.Vulkan` (or `OpenGLES3`).
  * Remove `XRMirror.cs` desktop blit and mirror shader setup; Quest standalone has no companion PC desktop window to blit to.
  * Change `OpenXRSettings.Instance.renderMode` from `MultiPass` to `SinglePassInstanced` (Multiview). MultiPass renders the entire scene twice, which severely bottlenecks mobile tiled GPUs on Quest 3.

---

#### 1.7 Keyboard / Mouse-Only Features
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:102-104, 175-266`: `HandleDebugKeys()` using `Keyboard.current`:
    * `T` (L179-180): `VRFrameTiming.Toggle()`
    * `Y` (L182-183): `VRFrameTiming.CycleRenderScale()`
    * `F1` (L185-186): `DumpCanvases()`
    * `F2` (L188-189): `UrpDiagnostics.Dump()`
    * `F3` (L191-192): `UrpDiagnostics.CycleTestMode()`
    * `L` (L194-195): `RenderDiagnostics.Toggle()`
    * `B` (L197-198): `VRHandDebug.Toggle()`
    * `I` (L200-201): `IdlePosePatch.Cycle()`
    * `K` (L203-204): `RenderDiagnostics.ToggleLod0Only()`
    * `J` (L206-207): `RenderDiagnostics.LogByName(MainCamera.instance.cam)`
    * `V` (L209-210): `RenderDiagnostics.LogShaders(MainCamera.instance.cam)`
    * `P` (L212-213): `UrpDiagnostics.ToggleDepthPriming()`
    * `M` (L215-216): `RenderDiagnostics.CycleMeshLodThreshold()`
    * `N` (L218-219): `RenderDiagnostics.ToggleForceMeshLod0()`
    * `G` (L221-222): `UrpDiagnostics.ToggleGpuResidentDrawer()`
    * `H` (L224-225): `UrpDiagnostics.ToggleSmallMeshCulling()`
    * `F4` (L227-228): `UIOverlay.SetLogging(!UIOverlay.Logging)`
    * `5` (L230-231): `VRRenderProbe.Probe(MainCamera.instance.cam)`
    * `6` (L233-234): `VRRenderProbe.CycleFix()`
    * `7` (L236-237): `VRModeSwitch.Toggle()`
    * `F7` (L239-240): `UrpDiagnostics.ToggleEdgeDetection()`
    * `F8` (L242-243): `VRLayerProbe.Toggle(MainCamera.instance.cam)`
    * `F9` (L245-250): `VRStereoCulling.Margin -= 0.1f`
    * `F10` (L252-256): `VRStereoCulling.Margin += 0.1f`
    * `F11` (L258-262): `VRStereoCulling.DisableOcclusion = !VRStereoCulling.DisableOcclusion`
    * `F12` (L264-265): `RenderDiagnostics.LogLookedAt(MainCamera.instance.cam)`
  * `external/PeakVR/src/PeakVR/Plugin.cs:162-173`: `HandleModeHotkey()` listening for `Keyboard.current[key]` (`KeyCode.F11`).
  * `external/PeakVR/src/PeakVR/VRHeadRig.cs:106-107`: `Keyboard.current.f5Key.wasPressedThisFrame` sets `resetHeight = true`.
  * `external/PeakVR/src/PeakVR/VRShoulderTwist.cs:59-74`: `kb.f8Key`, `kb.f7Key`, `kb.f6Key` to toggle shoulder twist, elbow clamp, and baseline recalibration.
  * `external/PeakVR/src/PeakVR/VRItemAim.cs:25-39`: `kb.f9Key`, `f10Key`, `f11Key`, `f12Key`, `f2Key`, `f3Key` adjust item aim position offsets.
  * `external/PeakVR/src/PeakVR/VRKeySetting.cs:120-136`: Listens to `Keyboard.current.allKeys` to rebind key codes.
  * `external/PeakVR/src/PeakVR/InputSchemePatch.cs:10-14`: Forces `InputScheme.KeyboardMouse` in VR.
  * `external/PeakVR/src/PeakVR/NavigationDeselectPatch.cs:9-33`: Clears selection to mimic `KeyboardMouse` interaction.
* Android Replacement:
  * Recenter (`F5`): Bind to Meta Quest long-press Oculus button or a VR wrist UI / settings button.
  * Mode switch (`F11`): Standalone build is VR-only; remove flat mode switching.
  * Debug hotkeys (`F1-F12`, `T`, `Y`, etc.): Move critical controls to an in-game VR debug settings canvas, a controller chord (e.g. both thumbstick clicks simultaneously), or `adb shell` broadcast commands.
  * Keyboard rebinding (`VRKeySetting`): Remove or replace with VR controller button remapping.
  * Input scheme: Adjust game UI logic to accept XR pointer raycasts natively rather than spoofing `KeyboardMouse`.

---

#### 1.8 Runtime Dependencies Preloading (`PreloadRuntimeDependencies`)
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:63-67, 314-351`: `PreloadRuntimeDependencies()` reads `RuntimeDeps/` relative to `Info.Location` and executes `Assembly.LoadFile` on all `.dll` files.
  * `external/PeakVR/Preloader/Preload.cs:52-138`: Copies `UnityOpenXR.dll`, `openxr_loader.dll`, `XRSDKOpenVR.dll`, `openvr_api.dll` into `PEAK_Data/Plugins/` and writes subsystem manifests.
* Android Replacement: Remove entirely. On Android, all native libraries (`libUnityOpenXR.so`, `libopenxr_loader.so`) reside in the APK's `lib/arm64-v8a/` directory, and managed assemblies are pre-linked/compiled into the APK (Mono or IL2CPP). Preloaders and dynamic Win32 DLL loading cannot run on Android.

---

#### 1.9 Asset Bundle Loading Path
* Citations:
  * `external/PeakVR/src/PeakVR/PeakAssets.cs:37-45`: `Path.Combine(Path.GetDirectoryName(Plugin.Config.AssemblyPath)!, "peakvr")` passed to `AssetBundle.LoadFromFile(path)`.
  * `external/PeakVR/src/PeakVR/AssetManager.cs:50-57`: Loads `lethalcompanyvr` and `lethalcompanyvr-levels` from `Plugin.Config.AssemblyPath`.
* Android Replacement:
  * Rebuild the asset bundle for Android target (`BuildTarget.Android`) using Vulkan shaders and ASTC texture compression.
  * Place in `Assets/StreamingAssets/peakvr` and load via `AssetBundle.LoadFromFile(Path.Combine(Application.streamingAssetsPath, "peakvr"))`, or embed the assets/prefabs directly into the Unity project build.

---

### 2. XR Initialization Flow, Loader Setup, and OpenXR Profiles

#### 2.1 Boot Sequence and XR Startup
* **Entry Point**: `external/PeakVR/src/PeakVR/Plugin.cs:78` calls `VRSession.StartAtBoot()`.
* **Execution Flow in `VRSession.StartAtBoot`**:
  * `external/PeakVR/src/PeakVR/VRSession.cs:14`: Calls `LCVR.OpenXR.Loader.InitializeXR()`.
  * `external/PeakVR/src/PeakVR/VRSession.cs:17-23`: If `OpenVRBackend.Active` is false, queries `LCVR.OpenXR.GetActiveRuntimeName(out var name)` and `GetActiveRuntimeVersion(...)` to log runtime details.
  * `external/PeakVR/src/PeakVR/VRSession.cs:25`: Calls `ApplyRenderSetup()`.
* **Execution Flow in `LCVR.OpenXR.Loader`**:
  * `external/PeakVR/src/PeakVR/OpenXR.cs:428-431`: `InitializeXR()` invokes `StartXR(atBoot: true)`.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:437-444`: Attempts `InitializeOpenVR(false)` if preferred, then `InitializeOpenXR()`, falling back to `InitializeOpenVR(true)` if OpenXR fails.
  * `external/PeakVR/src/PeakVR/OpenXR.cs:450-531`: In `InitializeOpenXR()`:
    1. Calls `InitializeScripts(false)` (L452).
    2. Verifies presence of `"OpenXR Input"` and `"OpenXR Display"` subsystem descriptors (L455-475).
    3. Checks `Native.IsElevated()` (L477).
    4. Evaluates `GetRuntimes()` and config override `Plugin.Config.OpenXRRuntimeFile.Value` (L485-528).
    5. Calls `InitializeXR(runtime)` (L595-635), which sets `XR_RUNTIME_JSON`, calls `xrGeneralSettings.InitXRSDK()` and `xrGeneralSettings.Start()`, then verifies `XRDisplaySubsystem` instances.

#### 2.2 XR Loader Setup and Settings
* Citations: `external/PeakVR/src/PeakVR/OpenXR.cs:637-675` (`InitializeScripts`):
  * `xrGeneralSettings ??= ScriptableObject.CreateInstance<XRGeneralSettings>();` (L639)
  * `xrManagerSettings ??= ScriptableObject.CreateInstance<XRManagerSettings>();` (L640)
  * `openXRLoader ??= ScriptableObject.CreateInstance<OpenXRLoader>();` (L644)
  * `xrGeneralSettings.Manager = xrManagerSettings;` (L647)
  * `((List<XRLoader>)xrManagerSettings.activeLoaders).Clear();` (L649)
  * `((List<XRLoader>)xrManagerSettings.activeLoaders).Add(xrLoader);` (L650)
  * `OpenXRSettings.Instance.renderMode = OpenXRSettings.RenderMode.MultiPass;` (L658)
  * `OpenXRSettings.Instance.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.None;` (L659)
  * `OpenXRSettings.Instance.optimizeBufferDiscards = true;` (L661)
  * Reflection on `typeof(OpenXRSettings).GetProperty("foveatedRenderingApi")`: sets value to the enum member containing `"SRP"` (L666-675).

#### 2.3 OpenXR Features and Interaction Profile Types Requested
* Citations: `external/PeakVR/src/PeakVR/OpenXR.cs:684-715` and `OpenXR.cs:718-761`:
  * **Interaction Profile Types**:
    1. `UnityEngine.XR.OpenXR.Features.Interactions.ValveIndexControllerProfile` (L684, 693)
    2. `UnityEngine.XR.OpenXR.Features.Interactions.HPReverbG2ControllerProfile` (L685, 694)
    3. `UnityEngine.XR.OpenXR.Features.Interactions.HTCViveControllerProfile` (L686, 695)
    4. `UnityEngine.XR.OpenXR.Features.Interactions.MicrosoftMotionControllerProfile` (L687, 696)
    5. `UnityEngine.XR.OpenXR.Features.Interactions.KHRSimpleControllerProfile` (L688, 697)
    6. `UnityEngine.XR.OpenXR.Features.Interactions.MetaQuestTouchProControllerProfile` (L689, 698)
    7. `UnityEngine.XR.OpenXR.Features.Interactions.OculusTouchControllerProfile` (L690, 699)
  * **Custom / Session Features**:
    8. `PeakVR.XRSessionMonitor` (L691, 700; defined in `external/PeakVR/src/PeakVR/XRSessionMonitor.cs:5` inheriting from `UnityEngine.XR.OpenXR.Features.OpenXRFeature`).
  * **Dynamic Foveated Rendering Feature**:
    9. Discovered at runtime via `EnableFoveationFeature()` (L718-761): searches all loaded assemblies for any non-abstract class assigning to `UnityEngine.XR.OpenXR.Features.OpenXRFeature` containing `"Foveat"` in its name (e.g. `UnityEngine.XR.OpenXR.Features.FoveatedRendering.FoveatedRenderingFeature`), creates an instance, sets `feature.enabled = true`, and adds it to `OpenXRSettings.Instance.features`.

---

### 3. Performance-Related Settings and Defaults

1. **Foveation**
   * Config Citation: `external/PeakVR/src/PeakVR/Config.cs:275-280`
     * Section: `"VR Graphics"`, Key: `"Foveated Rendering"`
     * Type: `ConfigEntry<float>`
     * **Default**: `0f` (Range: `0f` to `1f`, where 0 = off, 1 = strongest).
   * Implementation Citation: `external/PeakVR/src/PeakVR/VRFoveation.cs:19, 28-29`
     * Applies `XRDisplaySubsystem.foveatedRenderingFlags = FoveatedRenderingFlags.GazeAllowed` and `XRDisplaySubsystem.foveatedRenderingLevel = level`.

2. **Foliage**
   * Config Citation: `external/PeakVR/src/PeakVR/Config.cs:255-260`
     * Section: `"VR Graphics"`, Key: `"Foliage Draw Distance"`
     * Type: `ConfigEntry<float>`
     * **Default**: `0f` (Range: `0f` to `300f`, where 0 disables the limit / renders all).
   * Implementation Citation: `external/PeakVR/src/PeakVR/VRFoliage.cs:8-9, 64-66, 88-97`
     * Periodic scan (`ScanInterval = 3f`, `SpreadFrames = 4`) for shaders containing `"Foliage"` or `"Grass"`, setting `renderer.forceRenderingOff` when distance squared exceeds limit.

3. **Stereo Culling**
   * Frustum Margin Citation: `external/PeakVR/src/PeakVR/VRStereoCulling.cs:11`
     * Field: `public static float Margin`
     * **Default**: `1.4f` (Adjustable at runtime with `F9` and `F10` in `Plugin.cs:245-256`).
   * Occlusion Culling Citation: `external/PeakVR/src/PeakVR/VRStereoCulling.cs:15`
     * Field: `public static bool DisableOcclusion`
     * **Default**: `false` (i.e. `cam.useOcclusionCulling = true`; toggleable at runtime with `F11` in `Plugin.cs:258-262`).
   * Small Mesh / Per-Eye Culling Config Citation: `external/PeakVR/src/PeakVR/Config.cs:262-267`
     * Section: `"VR Graphics"`, Key: `"Fix Per-Eye Object Culling"`
     * Type: `ConfigEntry<bool>`
     * **Default**: `true` (Applies `UrpDiagnostics.ApplySmallMeshCulling()` in `UrpDiagnostics.cs:214-239`).

4. **Render Scale**
   * Game Setting Patch Citation: `external/PeakVR/src/PeakVR/RenderScaleSettingPatch.cs:5-16`
     * Postfixes PEAK's `RenderScaleSetting.ApplyValue()` to re-assert `VRRender.ApplySharpening()`.
   * Frame Timing Scale Cycling Citation: `external/PeakVR/src/PeakVR/VRFrameTiming.cs:37-39, 41-53`
     * Scales array: `{ 1f, 0.75f, 0.5f, 0.35f }`
     * **Default**: `1.0f` (index `0`; modifies `UnityEngine.XR.XRSettings.renderViewportScale`, cycled via key `Y` in `Plugin.cs:182-183`).
   * Image Sharpening / Upscaler Citation: `external/PeakVR/src/PeakVR/Config.cs:209-215`
     * Section: `"VR Graphics"`, Key: `"Make Image Sharper"`
     * Type: `ConfigEntry<string>`
     * **Default**: `"Enable"` (forces `upscalingFilter` to `Linear` and turns off TAA and MSAA in `VRRender.cs:101-138`).

5. **Far Plane**
   * Config Citation: `external/PeakVR/src/PeakVR/Config.cs:228-233`
     * Section: `"VR Graphics"`, Key: `"Far Plane Culling Distance"`
     * Type: `ConfigEntry<float>`
     * **Default**: `3000f` (Range: `500f` to `20000f`).
   * Implementation Citation: `external/PeakVR/src/PeakVR/VRRender.cs:154-171`
     * Sets `MainCamera.instance.cam.farClipPlane = distance`.

6. **Frame Timing**
   * Implementation Citation: `external/PeakVR/src/PeakVR/VRFrameTiming.cs:6-181`
     * State: `active = false`, `started = false` (L10-11)
     * **Default**: `Disabled` (Toggled via key `T` in `Plugin.cs:179-180`).
     * Interval: `Interval = 2f` (L8).
     * Records main thread, render thread, draw calls, batches, setPass, triangles, vertices, and GC allocations via `Unity.Profiling.ProfilerRecorder` and `UnityEngine.FrameTimingManager`.

7. **Other Performance / Graphics Settings in Config**
   * `LodBias`: `external/PeakVR/src/PeakVR/Config.cs:203-207` — Section: `"VR Graphics"`, Key: `"LOD Bias"`, Type: `float`, **Default**: `2.5f` (Range: `0.5f` to `5f`).
   * `DepthPrepass`: `external/PeakVR/src/PeakVR/Config.cs:235-241` — Section: `"VR Graphics"`, Key: `"Depth Prepass"`, Type: `bool`, **Default**: `true`.
   * `ForceDisableHBAO`: `external/PeakVR/src/PeakVR/Config.cs:222-226` — Section: `"VR Graphics"`, Key: `"Force Disable HBAO"`, Type: `bool`, **Default**: `true`.
   * `GpuOcclusionCulling`: `external/PeakVR/src/PeakVR/Config.cs:269-274` — Section: `"VR Graphics"`, Key: `"GPU Occlusion Culling"`, Type: `bool`, **Default**: `false`.
   * `ForegroundUI`: `external/PeakVR/src/PeakVR/Config.cs:242-248` — Section: `"VR Graphics"`, Key: `"Foreground UI"`, Type: `bool`, **Default**: `true`.
   * `ForegroundUIOverGeometry`: `external/PeakVR/src/PeakVR/Config.cs:249-254` — Section: `"VR Graphics"`, Key: `"Foreground UI Over Geometry"`, Type: `bool`, **Default**: `true`.
   * `FixHazardRendering`: `external/PeakVR/src/PeakVR/Config.cs:217-220` — Section: `"VR Graphics"`, Key: `"Fix Hazard Rendering"`, Type: `bool`, **Default**: `true`.

---

### 4. Use of PEAKLib.Core / PEAKLib.UI / ModConfig APIs by Type

#### 4.1 `PEAKLib.Core`
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:10`: `using PEAKLib.Core;`
* API Usage: None. The namespace is imported, but no classes, interfaces, structs, or methods from `PEAKLib.Core` are referenced anywhere in the source files.

#### 4.2 `PEAKLib.UI`
* **`PEAKLib.UI.MenuAPI`** (Static Class)
  * `MenuAPI.AddToSettingsMenu(Action<Transform>)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:194`
  * `MenuAPI.AddToPauseMenu(Action<Transform>)`
    * `external/PeakVR/src/PeakVR/VRCalibration.cs:19`
  * `MenuAPI.CreateChildPage(string, UIPage)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:216`
  * `MenuAPI.CreatePageWithBackground(string)`
    * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:33`
    * `external/PeakVR/src/PeakVR/VRCalibration.cs:63`
  * `MenuAPI.CreatePauseMenuButton(string)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:315`
    * `external/PeakVR/src/PeakVR/VRCalibration.cs:26`
  * `MenuAPI.CreateMenuButton(string)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:240, 249`
  * `MenuAPI.CreateButton(string)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:755`
    * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:72, 90`
    * `external/PeakVR/src/PeakVR/VRCalibration.cs:84, 93`
  * `MenuAPI.CreateText(string, string = ...)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:230, 605, 622, 636`
    * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:112`
    * `external/PeakVR/src/PeakVR/VRCalibration.cs:119`
    * `external/PeakVR/src/PeakVR/VRLogPanel.cs:38`
  * `MenuAPI.CreateScrollableContent(string)`
    * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:287`

* **`PEAKLib.UI.Elements.PeakCustomPage`** (Class)
  * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:15, 23, 31, 42-44, 75, 88, 96`
  * `external/PeakVR/src/PeakVR/VRCalibration.cs:15, 53, 61, 66-68, 96, 99`
  * Members used:
    * `.Open()` (`VRAboutPanel.cs:23`, `VRCalibration.cs:53`)
    * `.Close()` (`VRAboutPanel.cs:75`, `VRCalibration.cs:96`)
    * `.SelectOnOpen = false` (`VRAboutPanel.cs:42`, `VRCalibration.cs:66`)
    * `.CloseOnUICancel = true` (`VRAboutPanel.cs:43`, `VRCalibration.cs:67`)
    * `.CloseOnPause = true` (`VRAboutPanel.cs:44`, `VRCalibration.cs:68`)
    * `.CreateBackground(Color)` (`VRSettingsPage.cs:220`)
    * `.SetBackButton(Button)` (`VRSettingsPage.cs:247`)
    * `.SetOnOpen(Action)` (`VRSettingsPage.cs:313`)

* **`PEAKLib.UI.Elements.PeakElement`** (Component)
  * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:224, 264`

* **`PEAKLib.UI.Elements.PeakHorizontalTabs`** (Component)
  * `external/PeakVR/src/PeakVR/VRSettingsPage.cs:279, 284, 306, 336, 429, 442, 451`
  * Members used: `.AddTab(string)` (`VRSettingsPage.cs:306, 451`), `.RectTransform`

* **`PEAKLib.UI.Elements.PeakButton`** (Class / Return Type)
  * Members used:
    * `.OnClick(Action)` (`VRSettingsPage.cs:261, 318`, `VRAboutPanel.cs:75, 93`, `VRCalibration.cs:39, 87, 96`)
    * `.SetColor(Color)` (`VRSettingsPage.cs:242, 250, 316`)
    * `.SetWidth(float)` (`VRSettingsPage.cs:245, 252, 325`)
    * `.SetLocalizationIndex(string)` (`VRSettingsPage.cs:241`)
    * `.Button` (`VRSettingsPage.cs:247`)

* **`PEAKLib.UI.Elements.PeakText`** (Class / Return Type)
  * Members used:
    * `.SetFontSize(float)` (`VRSettingsPage.cs:231`)
    * `.SetColor(Color)` (`VRAboutPanel.cs:114`, `VRCalibration.cs:121`, `VRLogPanel.cs:39`)
    * `.SetText(string)` (`VRCalibration.cs:90, 161, 169, 187`)
    * `.TextMesh` (`VRSettingsPage.cs:235`, `VRLogPanel.cs:41`)

* **`PEAKLib.UI.Elements.ElementExtensions`** (Static Extension Methods)
  * Extension methods used:
    * `.ParentTo(...)` (`VRSettingsPage.cs:223, 232, 243, 251, 265, 278, 283, 288, 317, 605, 622, 636, 755`, `VRAboutPanel.cs:73, 91`, `VRCalibration.cs:31, 36, 85, 94`, `VRLogPanel.cs:38`)
    * `.ExpandToParent()` (`VRSettingsPage.cs:233, 289, 622, 636`, `VRLogPanel.cs:38`)
    * `.SetAnchorMinMax(...)` (`VRSettingsPage.cs:225`)
    * `.SetPosition(...)` (`VRSettingsPage.cs:226, 244`)
    * `.SetPivot(...)` (`VRSettingsPage.cs:227`)
    * `.SetSize(...)` (`VRSettingsPage.cs:228`)
    * `.SetOffsetMax(...)` (`VRSettingsPage.cs:290`)

* **`PEAKLib.UI.Elements.Settings.Templates`** (Static Class)
  * `Templates.SettingsCellPrefab` (`VRSettingsPage.cs:825`, `VRMenuFx.cs:11`)

* **`PEAKLib.UI.Elements.Settings.GenericBoolSetting`** (Class)
  * Instantiated in `external/PeakVR/src/PeakVR/VRSettingsPage.cs:852`

* **`PEAKLib.UI.Elements.Settings.GenericFloatSetting`** (Class)
  * Instantiated in `external/PeakVR/src/PeakVR/VRSettingsPage.cs:857`

* **`PEAKLib.UI.Elements.Settings.GenericEnumSetting<T>`** (Class)
  * Instantiated in `external/PeakVR/src/PeakVR/VRSettingsPage.cs:862`

* **`PEAKLib.UI.Elements.Settings.SettingInputUICell`** (Component)
  * Used via `GetComponent<SettingInputUICell>().Setup(...)` in `external/PeakVR/src/PeakVR/VRSettingsPage.cs:841`

* String references to PEAKLib:
  * `external/PeakVR/src/PeakVR/VRCanvasOwner.cs:36, 76`: Checks if canvas/assembly name contains `"PEAKLib"` to exempt PEAKLib UI from being classified as third-party mod overlays.

#### 4.3 `ModConfig`
* Citations:
  * `external/PeakVR/src/PeakVR/Plugin.cs:17`: `[BepInDependency("com.github.PEAKModding.PEAKLib.ModConfig", BepInDependency.DependencyFlags.SoftDependency)]`
  * `external/PeakVR/src/PeakVR/VRKeySetting.cs:13`: Code comment: `// A rebind row, the same shape ModConfig uses for other mods keybinds`
  * `external/PeakVR/src/PeakVR/VRAboutPanel.cs:82`: UI credit string: `Label(page, "ModConfig — PEAK Modding, MIT License", ...)`
* API Usage: None. PeakVR does not import any `ModConfig` namespace or invoke any `ModConfig` C# types directly. It only declares a soft BepInEx dependency so that ModConfig is ordered before PeakVR if present.
