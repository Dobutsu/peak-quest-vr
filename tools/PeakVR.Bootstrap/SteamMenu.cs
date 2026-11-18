using System;
using System.Collections;
using PeakQuest.Steam;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zorro.UI.Modal;

namespace PeakVR.Bootstrap
{
    /// <summary>
    /// Steam in the Quest's main menu (roadmap B2): a STEAM button under Credits that shows the account, logs in with
    /// account name and password typed on <see cref="ModalKeyboard"/>, then Steam Guard (approve in the Steam app, or
    /// type the app's code or an emailed one), and logs out. The game took its Steam path at start (SteamManager,
    /// Photon's Steam ticket), so a new login or a logout restarts it. Also callable from PeakViews scripts:
    ///   call PeakVR.Bootstrap.SteamMenu.Open      the same as pressing the button
    /// </summary>
    internal sealed class SteamMenu : MonoBehaviour
    {
        private const string Header = "STEAM";
        private const string RiskNote =
            "<size=80%>The headset logs in with an unofficial Steam client. Steam's rules do not allow that: the risk for " +
            "your account is small, but it is there. The password goes only to Steam and is not kept.</size>";

        private static SteamMenu instance;

        private MainMenu decorated;
        private Button button;
        private TextMeshProUGUI label;
        private float nextLabelUpdate;
        private bool running;

        internal static void Install()
        {
            var host = new GameObject("PeakQuest (Steam menu)");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            instance = host.AddComponent<SteamMenu>();
            // The main menu is looked for after a scene load only, for a few seconds: until sp92 the search ran every
            // 15 frames for as long as there was no menu, i.e. through every level (FindObjectOfType over a level's
            // hundreds of thousands of objects, part of a 20 ms hitch four times a second)
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => instance.searchUntil = Time.unscaledTime + SearchSeconds;
            instance.searchUntil = Time.unscaledTime + SearchSeconds;
        }

        private const float SearchSeconds = 20f;
        private float searchUntil;

        public static void Open()
        {
            if (instance && !instance.running)
                instance.StartCoroutine(instance.Run());
        }

        private void Update()
        {
            if (!decorated && Time.unscaledTime < searchUntil && Time.frameCount % 15 == 0)
            {
                var menu = FindObjectOfType<MainMenu>();
                if (menu && menu.creditsButton)
                {
                    decorated = menu;
                    AddButton(menu.creditsButton);
                }
            }

            if (label && Time.unscaledTime >= nextLabelUpdate)
            {
                nextLabelUpdate = Time.unscaledTime + 0.5f;
                var text = SteamSetup.Backend is SteamKitBackend backend
                    ? "STEAM: " + Shorten(backend.PersonaName.Length > 0 ? backend.PersonaName : SteamSetup.Session.AccountName, 14)
                    : "STEAM: LOG IN";
                if (label.text != text)
                    label.text = text;
            }
        }

        /// <summary>A copy of the Credits button, right under it</summary>
        private void AddButton(Button credits)
        {
            var copy = Instantiate(credits.gameObject, credits.transform.parent);
            copy.name = "PeakQuest SteamButton";
            // Before its Start: the localized "Credits" would come back
            foreach (var localized in copy.GetComponentsInChildren<LocalizedText>(true))
                DestroyImmediate(localized);
            copy.transform.SetSiblingIndex(credits.transform.GetSiblingIndex() + 1);

            button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(Open);
            label = copy.GetComponentInChildren<TextMeshProUGUI>(true);
            nextLabelUpdate = 0f;

            // Without a layout group the copy would sit on the original. It takes the place under Credits, and what
            // was below Credits (the Discord button and Quit) moves down a row: sp39 drew Discord over it (the user)
            if (!credits.transform.parent.GetComponent<LayoutGroup>())
            {
                var rect = (RectTransform)copy.transform;
                var source = (RectTransform)credits.transform;
                var step = source.rect.height * 1.15f;
                var creditsY = source.localPosition.y;
                foreach (Transform sibling in credits.transform.parent)
                {
                    if (sibling == copy.transform || sibling == credits.transform || !(sibling is RectTransform other))
                        continue;
                    if (other.localPosition.y < creditsY - 1f)
                        other.localPosition -= new Vector3(0f, step, 0f);
                }
                rect.anchoredPosition = source.anchoredPosition - new Vector2(0f, step);
            }
            Debug.Log($"[PeakQuest] Steam button added under {credits.transform.parent.name} (layout: {credits.transform.parent.GetComponent<LayoutGroup>()?.GetType().Name ?? "none"})");
        }

        private static string Shorten(string text, int length) =>
            text.Length <= length ? text : text.Substring(0, length - 2) + "..";

        private IEnumerator Run()
        {
            running = true;
            var page = HideMainPage();
            try
            {
                if (SteamSetup.Backend is SteamKitBackend backend && !backend.LoginRejected)
                    yield return Account(backend);
                else
                    yield return LogIn(SteamSetup.Backend is SteamKitBackend rejected && rejected.LoginRejected
                        ? "Steam no longer accepts the saved login. Log in again."
                        : null);
            }
            finally
            {
                running = false;
                if (page)
                {
                    page.alpha = 1f;
                    page.blocksRaycasts = true;
                }
            }
        }

        /// <summary>
        /// In VR PeakVR puts the modal in the main menu's plane, and the menu's own images (the logo, its black
        /// copy) draw over the modal's text and keys: the main page goes while these pages are open
        /// </summary>
        private CanvasGroup HideMainPage()
        {
            var page = decorated ? decorated.transform.root.Find("Canvas/MainPage") : null;
            if (!page)
                return null;
            var group = page.GetComponent<CanvasGroup>() ?? page.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            return group;
        }

        private IEnumerator Account(SteamKitBackend backend)
        {
            var name = backend.PersonaName.Length > 0 ? backend.PersonaName : SteamSetup.Session.AccountName;
            var answer = Ask(Header, backend.LoggedOn
                    ? $"Logged in as <b>{name}</b>."
                    : $"<b>{name}</b> is not connected to Steam right now. Check the headset's internet connection.",
                "LOG OUT", "BACK");
            while (answer.Value == 0)
                yield return null;
            if (answer.Value != 1)
                yield break;

            SteamSetup.LogOut();
            yield return Restart("Logged out of Steam. The game restarts to play offline.");
        }

        private IEnumerator LogIn(string reason)
        {
            var intro = Ask("STEAM LOGIN",
                (reason != null ? reason + "\n\n" : "") +
                "Log in with your Steam <b>account name</b> (not your profile name) and password, then confirm in the " +
                "Steam app on your phone.\n\n" + RiskNote,
                "LOG IN", "BACK");
            while (intro.Value == 0)
                yield return null;
            if (intro.Value != 1)
                yield break;

            var account = SteamSetup.Session.AccountName;
            string password = null;
            while (password == null)
            {
                var name = Keyboard("STEAM ACCOUNT NAME", account, false, false, 64, "NEXT", "BACK");
                while (name.Answer == 0 && Modal.IsOpen)
                    yield return null;
                if (name.Answer != 1)
                {
                    Modal.CloseModal();
                    yield break;
                }
                account = name.Text.Trim();
                if (account.Length == 0)
                    continue;

                var secret = Keyboard("PASSWORD", "", true, false, 128, "LOG IN", "BACK");
                while (secret.Answer == 0 && Modal.IsOpen)
                    yield return null;
                if (secret.Answer == 1 && secret.Text.Length > 0)
                    password = secret.Text;
                else if (!Modal.IsOpen)
                    yield break;
            }

            var login = SteamSetup.StartLogin(account, password);
            password = null;
            yield return Confirm(login);
        }

        /// <summary>From the password to a token: Steam Guard as the account has it set up</summary>
        private IEnumerator Confirm(PasswordLogin login)
        {
            var shown = (PasswordLogin.Step)(-1);
            Ref<int> popup = null;
            ModalKeyboard code = null;
            var codeSent = false;

            while (true)
            {
                var state = login.State;
                if (state == PasswordLogin.Step.Succeeded || state == PasswordLogin.Step.Failed)
                    break;

                // The code page stays while its code is checked
                var screen = state == PasswordLogin.Step.CheckingCode && code != null ? PasswordLogin.Step.WaitingForCode
                    : state == PasswordLogin.Step.CheckingCode || state == PasswordLogin.Step.CheckingPassword ? PasswordLogin.Step.Connecting
                    : state;
                if (screen != shown)
                {
                    shown = screen;
                    popup = null;
                    code = null;
                    switch (screen)
                    {
                        case PasswordLogin.Step.WaitingForApproval:
                            popup = login.ApprovalByEmail
                                ? Ask("STEAM GUARD", "Steam emailed you a link to confirm this sign-in. Open it, and the headset logs in.", "CANCEL")
                                : login.Code == PasswordLogin.CodeKind.App
                                    ? Ask("STEAM GUARD", "Approve the sign-in in the <b>Steam app</b> on your phone, or type the code the app shows.", "TYPE CODE", "CANCEL")
                                    : Ask("STEAM GUARD", "Approve the sign-in in the <b>Steam app</b> on your phone.", "CANCEL");
                            break;
                        case PasswordLogin.Step.WaitingForCode:
                            code = Keyboard(login.Code == PasswordLogin.CodeKind.Email
                                    ? $"CODE FROM THE EMAIL{(login.EmailDomain.Length > 0 ? " (" + login.EmailDomain + ")" : "")}"
                                    : "STEAM GUARD CODE FROM THE APP",
                                "", false, true, 5, "CONFIRM", "CANCEL");
                            codeSent = false;
                            break;
                        default:
                            popup = Ask("STEAM LOGIN", "Logging in to Steam...", "CANCEL");
                            break;
                    }
                }

                if (code != null)
                {
                    if (codeSent && state == PasswordLogin.Step.WaitingForCode && login.CodeRejected)
                    {
                        code.Warn("Wrong code, try again");
                        codeSent = false;
                    }
                    else if (!codeSent && code.Answer == 1)
                    {
                        if (code.Text.Length == 5)
                        {
                            login.SubmitCode(code.Text);
                            code.Warn("Checking...");
                            codeSent = true;
                        }
                        else
                            code.Warn("The code has 5 characters");
                        code.ResetAnswer();
                    }
                    else if (code.Answer == 2 || !Modal.IsOpen)
                        break;
                }
                else if (popup != null && popup.Value != 0)
                {
                    if (screen == PasswordLogin.Step.WaitingForApproval && popup.Value == 1 && login.Code == PasswordLogin.CodeKind.App && !login.ApprovalByEmail)
                    {
                        login.PreferCode();
                        shown = (PasswordLogin.Step)(-1);
                    }
                    else
                        break;
                }

                yield return null;
            }

            if (login.State != PasswordLogin.Step.Succeeded)
            {
                var failed = login.State == PasswordLogin.Step.Failed;
                login.Dispose();
                if (failed && login.FailureResult != SteamKit2.EResult.Cancelled)
                {
                    var ok = Ask("STEAM LOGIN", login.FailureMessage, "OK");
                    while (ok.Value == 0)
                        yield return null;
                }
                else if (Modal.IsOpen)
                    Modal.CloseModal();
                yield break;
            }

            SteamSetup.SaveLogin(login);
            login.Dispose();
            yield return Restart($"Logged in to Steam as <b>{login.AccountName}</b>. The game restarts to play online.");
        }

        private IEnumerator Restart(string message)
        {
            var answer = Ask(Header, message, "RESTART");
            while (answer.Value == 0)
                yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            SteamSetup.RestartGame();
        }

        private sealed class Ref<T>
        {
            public T Value;
        }

        /// <summary>The game's modal with a message and buttons; Value turns 1-based when one is pressed</summary>
        private static Ref<int> Ask(string title, string text, params string[] buttons)
        {
            var answer = new Ref<int>();
            var options = new ModalButtonsOption.Option[buttons.Length];
            for (var i = 0; i < buttons.Length; i++)
            {
                var index = i + 1;
                options[i] = new ModalButtonsOption.Option(buttons[i], () => answer.Value = index);
            }
            // Closed some other way (the modal closes with its buttons, which set the answer first)
            Modal.OpenModal(new DefaultHeaderModalOption(title, ""), new ModalTextAndButtons(text, options),
                () => { if (answer.Value == 0) answer.Value = -1; });
            return answer;
        }

        private static ModalKeyboard Keyboard(string title, string initial, bool masked, bool upperOnly, int maxLength,
            params string[] actions)
        {
            var keyboard = new ModalKeyboard(initial, masked, upperOnly, maxLength, actions);
            Modal.OpenModal(new DefaultHeaderModalOption(title, ""), keyboard);
            return keyboard;
        }
    }
}
