using System.Collections.Generic;
using System.Reflection;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MoonsweepersBlueprints
{
    // Reads keyboard and mouse directly from the Unity Input System.
    internal static class Keys
    {
        private static readonly Dictionary<string, PropertyInfo> KeyProperties = new Dictionary<string, PropertyInfo>();

        public static Keyboard Keyboard => Keyboard._current_k__BackingField;
        public static Mouse Mouse => Mouse.current;

        public static bool Ctrl => Keyboard != null && (Keyboard.leftCtrlKey.isPressed || Keyboard.rightCtrlKey.isPressed);
        public static bool Shift => Keyboard != null && (Keyboard.leftShiftKey.isPressed || Keyboard.rightShiftKey.isPressed);
        public static bool Alt => Keyboard != null && (Keyboard.leftAltKey.isPressed || Keyboard.rightAltKey.isPressed);

        public static bool Hotkey(string keyName) => Ctrl && Pressed(keyName);

        public static bool Pressed(string keyName)
        {
            var key = ByName(keyName);
            return key != null && key.wasPressedThisFrame;
        }

        public static bool Escape => Keyboard != null && Keyboard.escapeKey.wasPressedThisFrame;
        public static bool Enter => Keyboard != null && (Keyboard.enterKey.wasPressedThisFrame || Keyboard.numpadEnterKey.wasPressedThisFrame);
        public static bool LeftClick => Mouse != null && Mouse.leftButton.wasPressedThisFrame;
        public static bool LeftHeld => Mouse != null && Mouse.leftButton.isPressed;
        public static bool LeftReleased => Mouse != null && Mouse.leftButton.wasReleasedThisFrame;
        public static bool RightClick => Mouse != null && Mouse.rightButton.wasPressedThisFrame;

        // +1 for each wheel step up, -1 for each step down.
        public static int WheelSteps
        {
            get
            {
                var value = Mouse != null ? Mouse.scroll.y.ReadValue() : 0f;
                return value > 0.01f ? 1 : value < -0.01f ? -1 : 0;
            }
        }

        public static KeyControl ByName(string keyName)
        {
            if (Keyboard == null || string.IsNullOrEmpty(keyName))
                return null;
            if (!KeyProperties.TryGetValue(keyName, out var property))
            {
                property = typeof(Keyboard).GetProperty(keyName);
                if (property == null)
                    Plugin.Logger.LogWarning($"Unknown key '{keyName}' in config.");
                KeyProperties[keyName] = property;
            }
            return property?.GetValue(Keyboard) as KeyControl;
        }

        public static void RegisterHotkey(string keyName)
        {
            var key = ByName(keyName);
            if (key != null)
                InputBlocker.HotkeyKeys.Add(key.keyCode);
        }

        public static string Label(string keyName) =>
            keyName.EndsWith("Key") ? keyName.Substring(0, keyName.Length - 3).ToUpperInvariant() : keyName;

        private static readonly string[] TypingKeyNames = BuildTypingKeyNames();

        private static string[] BuildTypingKeyNames()
        {
            var names = new List<string>();
            for (var letter = 'a'; letter <= 'z'; letter++)
                names.Add(letter + "Key");
            for (var digit = 0; digit <= 9; digit++)
                names.Add($"digit{digit}Key");
            names.Add("minusKey");
            return names.ToArray();
        }

        // Characters typed this frame, using the current keyboard layout (e.g. Swiss Z/Y).
        public static string TypedText()
        {
            if (Keyboard == null)
                return "";
            var typed = "";
            foreach (var name in TypingKeyNames)
            {
                var key = ByName(name);
                if (key == null || !key.wasPressedThisFrame)
                    continue;
                var character = key.displayName;
                if (string.IsNullOrEmpty(character) || character.Length != 1)
                    continue;
                typed += Shift ? character.ToUpperInvariant() : character.ToLowerInvariant();
            }
            if (Keyboard.spaceKey.wasPressedThisFrame)
                typed += " ";
            return typed;
        }
    }
}
