using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PeakQuest.Editor
{
    /// <summary>
    /// The game reads its input through the Input System's project-wide actions (InputSystem.actions:
    /// InputHandler.OnCreated finds the "Default" map, UIInputHandler "UIConfirm" and the others). AssetRipper exports
    /// the actions asset (InputSystem_Actions) but not the setting that makes it project-wide, so InputSystem.actions
    /// was null on the Quest: InputHandler threw every frame, GameHandler stopped registering its services, and no
    /// input reached the game or PeakVR.
    /// </summary>
    internal static class InputActionsSetup
    {
        public static void Apply()
        {
            var asset = AssetDatabase.FindAssets("t:InputActionAsset")
                .Select(g => AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault(a => a != null && a.FindActionMap("Default") != null && a.FindAction("UIConfirm") != null);
            if (asset == null)
            {
                Debug.LogError("[InputActionsSetup] the game's input actions (Default map, UIConfirm) not found");
                return;
            }

            InputSystem.actions = asset;
            Debug.Log($"[InputActionsSetup] project-wide actions: {AssetDatabase.GetAssetPath(asset)}");
        }
    }
}
