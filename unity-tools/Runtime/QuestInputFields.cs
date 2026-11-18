using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// Text fields on the headset (the room code, the chat, the settings' number fields): PeakVR's own VR keyboard
    /// types into them, the system keyboard must stay out. On Android TMP_InputField opens the system's soft keyboard
    /// when a field activates (on a Quest always, TouchScreenKeyboardShouldBeUsed; on a Pico too). Meta's refuses
    /// ("Oculus overlay keyboard is disabled": no oculus.software.overlay_keyboard in the manifest), Pico's does not
    /// show in VR, and TMP's LateUpdate then sees no visible keyboard and deselects the field, every frame: PeakVR's
    /// keyboard selects it again, TMP drops it again, and no code could be typed (16.11, Quest and Pico 4 Ultra).
    /// With shouldHideSoftKeyboard TMP edits in place, from the key events PeakVR's keyboard sends (ProcessEvent).
    /// Every field gets it: a sweep at each scene load and once a second, and the selected field each frame, after
    /// the event system has selected it and before TMP activates it in its LateUpdate.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class QuestInputFields : MonoBehaviour
    {
        private float nextSweep;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Application.platform != RuntimePlatform.Android)
                return;
            var go = new GameObject("PeakQuest InputFields");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            var instance = go.AddComponent<QuestInputFields>();
            SceneManager.sceneLoaded += (_, _) => instance.nextSweep = 0f;
        }

        private void Update()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.TryGetComponent<TMP_InputField>(out var field))
                Fix(field);

            if (Time.unscaledTime < nextSweep)
                return;
            nextSweep = Time.unscaledTime + 1f;
            var n = 0;
            foreach (var f in FindObjectsByType<TMP_InputField>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (Fix(f))
                    n++;
            if (n > 0)
                Debug.Log($"[QuestInputFields] system keyboard off for {n} text fields");
        }

        private static bool Fix(TMP_InputField field)
        {
            if (field.shouldHideSoftKeyboard)
                return false;
            field.shouldHideSoftKeyboard = true;
            return true;
        }
    }
}
