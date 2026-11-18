using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zorro.UI.Modal;

namespace PeakVR.Bootstrap
{
    /// <summary>
    /// The game's modal (Zorro.UI.Modal, which PeakVR shows in the world in VR) with a typed line and an on-screen
    /// keyboard pressed with the laser, and the page's own buttons. Unlike the modal's button row, nothing here closes
    /// the modal: the caller reads <see cref="Answer"/> and opens the next page or closes it.
    /// </summary>
    internal sealed class ModalKeyboard : ModalContentOption
    {
        private static readonly string[] Letters = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };
        private static readonly string[] Symbols = { "!@#$%^&*()", "-_=+[]{};:", "'\",.<>/?\\|", "`~" };

        // Fits the modal's input area (1000 x 440): two lines, five rows of keys, the actions
        private const float KeyHeight = 52f;
        /// <summary>The typed line and the warning: about the widest key row (10 keys of 60 with 4 between: 636)</summary>
        private const float LineWidth = 700f;

        private readonly bool masked;
        private readonly bool upperOnly;
        private readonly int maxLength;
        private readonly string[] actions;
        private readonly StringBuilder text;

        private TextMeshProUGUI line;
        private TextMeshProUGUI warning;
        private readonly List<(TextMeshProUGUI label, char key)> keyLabels = new List<(TextMeshProUGUI, char)>();
        private bool shift;
        private bool symbols;
        private Transform keyRows;
        private GameObject buttonTemplate;

        /// <summary>0 while open, else the 1-based index of the action pressed</summary>
        public int Answer { get; private set; }

        public string Text => text.ToString();

        /// <summary>For a page that stays after its action (a code that was not accepted)</summary>
        public void ResetAnswer() => Answer = 0;

        public ModalKeyboard(string initial, bool masked, bool upperOnly, int maxLength, params string[] actions)
        {
            text = new StringBuilder(initial ?? "");
            this.masked = masked;
            this.upperOnly = upperOnly;
            this.maxLength = maxLength;
            this.actions = actions;
        }

        public void Warn(string message)
        {
            if (warning)
                warning.text = message;
        }

        public override void Setup(Transform parent)
        {
            // The modal's own button row, for its button prefab (the game's look); the row itself goes
            var field = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("ButtonsInputField"), parent);
            var prefab = field.GetComponent<ModalButtonsField>().m_buttonPrefab;
            // The modal's InputFields places its children by their top and does not size them: the column grows down
            var root = Column(parent, "PeakQuest Keyboard", 8f);
            ((RectTransform)root).pivot = new Vector2(0.5f, 1f);
            buttonTemplate = UnityEngine.Object.Instantiate(prefab, parent);
            buttonTemplate.SetActive(false);
            UnityEngine.Object.Destroy(field);

            var lineObject = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SubheaderModalField"), root);
            Size(lineObject, LineWidth, 48f);
            line = lineObject.GetComponentInChildren<TextMeshProUGUI>();
            // The subheader field auto-sizes its text: sp38 showed the typed line far smaller than the key labels
            line.enableAutoSizing = false;
            line.fontSize = 40f;
            line.enableWordWrapping = false;
            line.overflowMode = TextOverflowModes.Ellipsis;

            var warningObject = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SubheaderModalField"), root);
            Size(warningObject, LineWidth, 28f);
            warning = warningObject.GetComponentInChildren<TextMeshProUGUI>();
            warning.fontSize = 26f;
            warning.color = new Color(1f, 0.35f, 0.3f);
            warning.text = "";

            keyRows = Column(root, "Keys", 4f);
            BuildKeys();

            var actionRow = Row(root, "Actions", 56f, 16f);
            // Callers pass the forward action first (NEXT, LOG IN, CONFIRM) and back/cancel last; shown the other way
            // round, back on the left and forward on the right (the user, 02.11). The answer keeps the caller's index
            for (var i = actions.Length - 1; i >= 0; i--)
            {
                var index = i + 1;
                Key(actionRow, actions[i], 240f, () => Answer = index, 56f);
            }

            Refresh();
        }

        private void BuildKeys()
        {
            foreach (Transform child in keyRows)
                UnityEngine.Object.Destroy(child.gameObject);
            keyLabels.Clear();

            var rows = symbols ? Symbols : Letters;
            for (var r = 0; r < rows.Length; r++)
            {
                var row = Row(keyRows, "Row", KeyHeight, 4f);
                if (r == rows.Length - 1 && !upperOnly)
                    Key(row, "SHIFT", 124f, () => { shift = !shift; Refresh(); });
                foreach (var c in rows[r])
                {
                    var key = c;
                    var label = Key(row, key.ToString(), 60f, () => Type(key));
                    keyLabels.Add((label, key));
                }
                if (r == rows.Length - 1)
                    Key(row, "DEL", 124f, () => { if (text.Length > 0) text.Length--; Refresh(); });
            }

            var last = Row(keyRows, "Row", KeyHeight, 4f);
            if (!upperOnly)
                Key(last, symbols ? "abc" : "#+=", 124f, () => { symbols = !symbols; BuildKeys(); Refresh(); });
            if (!upperOnly)
                Key(last, "SPACE", 316f, () => Type(' '));
            Key(last, "CLEAR", 150f, () => { text.Length = 0; Refresh(); });
        }

        private void Type(char key)
        {
            if (maxLength > 0 && text.Length >= maxLength)
                return;
            if (upperOnly || shift)
                key = char.ToUpperInvariant(key);
            text.Append(key);
            if (shift && !upperOnly)
                shift = false; // one capital, like a phone keyboard
            Warn("");
            Refresh();
        }

        private void Refresh()
        {
            if (!line)
                return;
            var shown = masked ? new string('*', text.Length) : text.ToString();
            line.text = shown + "<color=#ffffff80>_</color>";
            foreach (var (label, key) in keyLabels)
                if (label)
                    label.text = (upperOnly || shift ? char.ToUpperInvariant(key) : key).ToString();
        }

        /// <summary>
        /// The column sizes its children to their preferred size, and the subheader field asks for no width: without
        /// one the typed line was 0 wide and showed nothing (sp37)
        /// </summary>
        private static void Size(GameObject go, float width, float height)
        {
            var layout = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
        }

        private TextMeshProUGUI Key(Transform row, string caption, float width, Action pressed, float height = KeyHeight)
        {
            var key = UnityEngine.Object.Instantiate(buttonTemplate, row);
            key.SetActive(true);
            key.name = "Key " + caption;
            var layout = key.GetComponent<LayoutElement>() ?? key.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = width;
            layout.minHeight = layout.preferredHeight = height;
            layout.flexibleWidth = 0f;
            var label = key.GetComponentInChildren<TextMeshProUGUI>();
            label.text = caption;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 28f;
            var button = key.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => pressed());
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return label;
        }

        private static Transform Column(Transform parent, string name, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            go.transform.SetParent(parent, false);
            var group = go.GetComponent<VerticalLayoutGroup>();
            group.spacing = spacing;
            group.childAlignment = TextAnchor.UpperCenter;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            var fitter = go.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return go.transform;
        }

        private static Transform Row(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var group = go.GetComponent<HorizontalLayoutGroup>();
            group.spacing = spacing;
            group.childAlignment = TextAnchor.MiddleCenter;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            go.GetComponent<LayoutElement>().preferredHeight = height;
            return go.transform;
        }
    }

    /// <summary>A text body for the game's modal (the subheader field's look), with no buttons of its own</summary>
    internal sealed class ModalText : ModalContentOption
    {
        private readonly string text;

        public ModalText(string text) => this.text = text;

        public override void Setup(Transform parent)
        {
            var field = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SubheaderModalField"), parent);
            field.GetComponentInChildren<TextMeshProUGUI>().text = text;
        }
    }

    /// <summary>A body and the modal's button row together</summary>
    internal sealed class ModalTextAndButtons : ModalContentOption
    {
        private readonly string text;
        private readonly ModalButtonsOption buttons;

        public ModalTextAndButtons(string text, params ModalButtonsOption.Option[] options)
        {
            this.text = text;
            buttons = new ModalButtonsOption(options);
        }

        public override void Setup(Transform parent)
        {
            if (!string.IsNullOrEmpty(text))
                new ModalText(text).Setup(parent);
            buttons.Setup(parent);
        }
    }
}
