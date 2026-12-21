using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.NativeTypes;

namespace PeakQuest
{
    /// <summary>
    /// The display refresh rate the game asks for (XR_FB_display_refresh_rate), 72 Hz. Without a request the session
    /// keeps the rate the headset already runs at, and the shell switches to 90 Hz by itself ("set refresh-rate: 90Hz
    /// by Overlay Client", e.g. while the screen is captured). docs/roadmap.md, C5.
    ///   QuestRefreshRate.Request 90    QuestRefreshRate.Log    (quest-diag.sh invoke, or a PeakViews script)
    /// </summary>
#if UNITY_EDITOR
    [UnityEditor.XR.OpenXR.Features.OpenXRFeature(UiName = "PEAK Quest refresh rate",
        BuildTargetGroups = new[] { UnityEditor.BuildTargetGroup.Android },
        Company = "PeakQuest",
        Desc = "Requests the display refresh rate at session start (XR_FB_display_refresh_rate).",
        OpenxrExtensionStrings = Extension,
        Version = "1.0.0",
        FeatureId = FeatureId)]
#endif
    public class QuestRefreshRate : OpenXRFeature
    {
        public const string FeatureId = "com.peakquest.refreshrate";
        private const string Extension = "XR_FB_display_refresh_rate";

        /// <summary>Hz asked for when the session is created and begins</summary>
        public float refreshRate = 72f;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetInstanceProcAddr(ulong instance, [MarshalAs(UnmanagedType.LPStr)] string name, out IntPtr function);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int RequestRate(ulong session, float rate);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetRate(ulong session, out float rate);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EnumerateRates(ulong session, uint capacity, out uint count, [Out] float[] rates);

        private static RequestRate request;
        private static GetRate get;
        private static EnumerateRates enumerate;
        private static ulong session;
        private static float wanted = 72f;

        protected override bool OnInstanceCreate(ulong xrInstance)
        {
            wanted = refreshRate;
            if (!OpenXRRuntime.IsExtensionEnabled(Extension))
            {
                Debug.Log($"[QuestRefreshRate] {Extension} not enabled, the rate stays the headset's");
                return true;
            }
            var procAddr = Marshal.GetDelegateForFunctionPointer<GetInstanceProcAddr>(xrGetInstanceProcAddr);
            request = Resolve<RequestRate>(procAddr, xrInstance, "xrRequestDisplayRefreshRateFB");
            get = Resolve<GetRate>(procAddr, xrInstance, "xrGetDisplayRefreshRateFB");
            enumerate = Resolve<EnumerateRates>(procAddr, xrInstance, "xrEnumerateDisplayRefreshRatesFB");
            return true;
        }

        protected override void OnSessionCreate(ulong xrSession)
        {
            session = xrSession;
            Request(wanted);
        }

        protected override void OnSessionBegin(ulong xrSession)
        {
            session = xrSession;
            Request(wanted);
        }

        /// <summary>
        /// Back in focus: the system menu runs the display at its own rate and does not always hand the app's back
        /// (the first friend game, 02.11: 90 Hz for a minute after the Meta menu, the game at 34-39 of 90)
        /// </summary>
        protected override void OnSessionStateChange(int oldState, int newState)
        {
            const int focused = 5; // XR_SESSION_STATE_FOCUSED
            if (newState == focused && session != 0)
                Request(wanted);
        }

        protected override void OnSessionDestroy(ulong xrSession)
        {
            if (session == xrSession)
                session = 0;
        }

        /// <summary>Asks the runtime for that rate now (and at the next session start)</summary>
        public static void Request(float hz)
        {
            wanted = hz;
            if (request == null || session == 0)
            {
                Debug.Log($"[QuestRefreshRate] {hz} Hz wanted, no {(request == null ? "extension" : "session")} yet");
                return;
            }
            var result = request(session, hz);
            Debug.Log($"[QuestRefreshRate] request {hz} Hz: {(XrResult)result}, {Describe()}");
        }

        /// <summary>The display's rate now (0: no session or no extension)</summary>
        public static float Current
        {
            get
            {
                if (get == null || session == 0 || get(session, out var hz) != 0)
                    return 0f;
                return hz;
            }
        }

        /// <summary>The current rate and the ones the display offers</summary>
        public static void Log() => Debug.Log($"[QuestRefreshRate] {Describe()}");

        private static string Describe()
        {
            if (get == null || session == 0)
                return "no session";
            get(session, out var current);
            var offered = "";
            if (enumerate != null && enumerate(session, 0, out var count, null) == 0 && count > 0)
            {
                var rates = new float[count];
                if (enumerate(session, count, out count, rates) == 0)
                    offered = $" of {string.Join("/", rates)}";
            }
            return $"display at {current} Hz{offered}";
        }

        private static T Resolve<T>(GetInstanceProcAddr procAddr, ulong instance, string name) where T : Delegate
        {
            var result = procAddr(instance, name, out var function);
            if (result != 0 || function == IntPtr.Zero)
            {
                Debug.Log($"[QuestRefreshRate] {name}: {(XrResult)result}");
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer<T>(function);
        }
    }
}
