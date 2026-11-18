using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace PeakQuest
{
    /// <summary>
    /// The throw's charge bar (GUIManager.throwBar, the HUD's "Throw"): the game draws the fill as a 540x540 radial
    /// fan centred on the reticle (Radial360 from the top, 0.692 to 0.808 of a turn: the 42 degrees the curved bar
    /// spans at its right) and clips it to the bar with a stencil Mask (BarMask, sprite UI_Throw_Fill). On the headset
    /// the fan showed outside the bar's frame (the user, 17.11): the mask clips nothing there. Without depending on the
    /// stencil, the fill becomes the bar's own shape filled from the bottom up: the fill Image takes the mask's
    /// sprite, place and size, the mask's own Image goes off, and each frame, after GUIManager.LateUpdate set the
    /// fan's fillAmount, the amount is mapped back to the charge (0-1).
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class QuestThrowBar : MonoBehaviour
    {
        private const float FanFrom = 0.692f, FanTo = 0.808f;

        private static Type guiManager;
        private static FieldInfo instanceField, barField, goField;
        private Image bar;
        private GameObject barGO;
        private bool failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Application.platform != RuntimePlatform.Android)
                return;
            var go = new GameObject("PeakQuest ThrowBar");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<QuestThrowBar>();
        }

        private void LateUpdate()
        {
            if (failed)
                return;
            if (bar == null)
            {
                if (!Find())
                    return;
            }
            if (barGO != null && barGO.activeInHierarchy)
                bar.fillAmount = Mathf.Clamp01((bar.fillAmount - FanFrom) / (FanTo - FanFrom));
        }

        private bool Find()
        {
            try
            {
                if (guiManager == null)
                {
                    guiManager = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("GUIManager")).FirstOrDefault(t => t != null);
                    if (guiManager == null)
                    {
                        failed = true;
                        return false;
                    }
                    const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic;
                    instanceField = guiManager.GetField("instance", all | BindingFlags.Static);
                    barField = guiManager.GetField("throwBar", all | BindingFlags.Instance);
                    goField = guiManager.GetField("throwGO", all | BindingFlags.Instance);
                }
                var manager = instanceField?.GetValue(null) as UnityEngine.Object;
                if (manager == null || barField?.GetValue(manager) is not Image image || image == null)
                    return false;
                barGO = goField?.GetValue(manager) as GameObject;
                if (!Reshape(image))
                {
                    // a layout this does not know: leave the game's bar alone
                    failed = true;
                    Debug.Log("[QuestThrowBar] the throw bar's layout is not the known one, left as it is");
                    return false;
                }
                bar = image;
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Debug.Log($"[QuestThrowBar] {e.Message}");
                return false;
            }
        }

        private static bool Reshape(Image fill)
        {
            var maskT = fill.transform.parent;
            if (maskT == null || !maskT.TryGetComponent<Mask>(out var mask) || !maskT.TryGetComponent<Image>(out var shape)
                || shape.sprite == null || fill.type != Image.Type.Filled || fill.fillMethod != Image.FillMethod.Radial360)
                return false;
            var maskRt = (RectTransform)maskT;
            var fillRt = fill.rectTransform;
            fillRt.SetParent(maskRt.parent, false);
            fillRt.SetSiblingIndex(maskRt.GetSiblingIndex() + 1);
            fillRt.anchorMin = maskRt.anchorMin;
            fillRt.anchorMax = maskRt.anchorMax;
            fillRt.pivot = maskRt.pivot;
            fillRt.anchoredPosition = maskRt.anchoredPosition;
            fillRt.sizeDelta = maskRt.sizeDelta;
            fillRt.localRotation = maskRt.localRotation;
            fillRt.localScale = maskRt.localScale;
            fill.sprite = shape.sprite;
            fill.preserveAspect = false;
            fill.fillMethod = Image.FillMethod.Vertical;
            fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            mask.enabled = false;
            shape.enabled = false;
            Debug.Log($"[QuestThrowBar] the throw bar's fill is the bar's own shape ({shape.sprite.name}), filled from the bottom");
            return true;
        }
    }
}
