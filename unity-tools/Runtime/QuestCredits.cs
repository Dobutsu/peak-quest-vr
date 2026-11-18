using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakQuest
{
    /// <summary>
    /// "PEAK Quest sp62 by Dobutsu" in the main menu, a line under the game's own version (Title: MainMenu/Canvas/
    /// MainPage/Version, top left), smaller and grey so it does not stand out: which build of the port this is and who
    /// made it (the user, 03.11, as in REPO Quest). The build's name comes from the APK's (QuestBuild.BuildApk writes
    /// Resources/PeakQuestBuild.txt)
    /// </summary>
    public static class QuestCredits
    {
        public const string Author = "Dobutsu";

        public static string BuildName
        {
            get
            {
                var asset = Resources.Load<TextAsset>("PeakQuestBuild");
                return asset != null && asset.text.Trim().Length > 0 ? asset.text.Trim() : Application.version;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => SceneManager.sceneLoaded += (scene, _) => Add(scene);

        private static void Add(Scene scene)
        {
            // where the game shows its version (VersionString)
            if (!scene.name.Contains("Title") && !scene.name.Contains("MainMenu"))
                return;
            foreach (var text in Object.FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (text.name != "Version" || text.transform.parent == null || text.transform.parent.name != "MainPage" || text.gameObject.scene != scene)
                    continue;
                if (text.transform.parent.Find("PeakQuest Credits") != null)
                    continue;
                var copy = Object.Instantiate(text.gameObject, text.transform.parent);
                copy.name = "PeakQuest Credits";
                // Only the text: the copy's VersionString would write the game's version over it in its Start
                foreach (var behaviour in copy.GetComponents<MonoBehaviour>())
                    if (behaviour is not TMPro.TextMeshProUGUI)
                        Object.DestroyImmediate(behaviour);
                var label = copy.GetComponent<TMPro.TextMeshProUGUI>();
                label.text = $"PEAK Quest {BuildName} by {Author}";
                label.fontSize = text.fontSize * 0.75f;
                label.color = new Color(0.7f, 0.7f, 0.7f, 0.45f);
                label.raycastTarget = false;
                var rt = (RectTransform)copy.transform;
                var source = (RectTransform)text.transform;
                rt.anchoredPosition = source.anchoredPosition + new Vector2(0f, -text.fontSize * 1.3f);
                Debug.Log($"[QuestCredits] '{label.text}' under the version in {scene.name}");
            }
        }
    }
}
