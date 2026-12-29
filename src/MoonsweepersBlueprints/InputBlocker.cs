using System;
using System.Collections.Generic;
using HarmonyLib;
using MoonCleaners;
using UnityEngine.InputSystem;

namespace MoonsweepersBlueprints
{
    // Keeps the game from reacting to input that belongs to the mod, by answering "not pressed"
    // for selected game key bindings. The mod reads keys and mouse directly, so it is not affected.
    [HarmonyPatch]
    internal static class InputBlocker
    {
        public enum Level { None, Clicks, Everything }

        // Set by the controller every frame.
        public static Level Current = Level.None;
        // Keys of the mod's Ctrl hotkeys, so e.g. Ctrl+C does not also crouch.
        public static readonly HashSet<Key> HotkeyKeys = new HashSet<Key>();

        // Frame number up to which the pause menu must not react to Escape (set when the mod used Escape).
        public static int SwallowEscapeUntilFrame = -1;

        private static readonly HashSet<IntPtr> clickBindings = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, Key[]> bindingKeys = new Dictionary<IntPtr, Key[]>();
        private static int cachedBindingsVersion = -1;
        private static bool loggedFirstBlock;

        [HarmonyPatch(typeof(MoonInput.Binding), nameof(MoonInput.Binding.Pressed), MethodType.Getter)]
        [HarmonyPostfix]
        private static void AfterPressed(MoonInput.Binding __instance, ref bool __result) => Filter(__instance, ref __result);

        [HarmonyPatch(typeof(MoonInput.Binding), nameof(MoonInput.Binding.Held), MethodType.Getter)]
        [HarmonyPostfix]
        private static void AfterHeld(MoonInput.Binding __instance, ref bool __result) => Filter(__instance, ref __result);

        [HarmonyPatch(typeof(MoonInput.Binding), nameof(MoonInput.Binding.Released), MethodType.Getter)]
        [HarmonyPostfix]
        private static void AfterReleased(MoonInput.Binding __instance, ref bool __result) => Filter(__instance, ref __result);

        [HarmonyPatch(typeof(MoonInput.Binding), nameof(MoonInput.Binding.KeyPressed), MethodType.Getter)]
        [HarmonyPostfix]
        private static void AfterKeyPressed(MoonInput.Binding __instance, ref bool __result) => Filter(__instance, ref __result);

        [HarmonyPatch(typeof(MoonInput.Binding), nameof(MoonInput.Binding.KeyHeld), MethodType.Getter)]
        [HarmonyPostfix]
        private static void AfterKeyHeld(MoonInput.Binding __instance, ref bool __result) => Filter(__instance, ref __result);

        // The pause menu reads Escape itself, so it is kept closed while a blueprint mode uses Escape.
        [HarmonyPatch(typeof(MoonPauseMenu), nameof(MoonPauseMenu.HandleEscape))]
        [HarmonyPrefix]
        private static bool BeforeHandleEscape() => !EscapeBelongsToMod();

        [HarmonyPatch(typeof(MoonPauseMenu), nameof(MoonPauseMenu.Open))]
        [HarmonyPrefix]
        private static bool BeforeOpen(ref bool __result)
        {
            if (!EscapeBelongsToMod())
                return true;
            __result = false;
            return false;
        }

        private static bool EscapeBelongsToMod() =>
            Current != Level.None || UnityEngine.Time.frameCount <= SwallowEscapeUntilFrame;

        private static void Filter(MoonInput.Binding binding, ref bool result)
        {
            if (!result || binding == null)
                return;
            try
            {
                if (ShouldBlock(binding))
                {
                    result = false;
                    if (!loggedFirstBlock)
                    {
                        loggedFirstBlock = true;
                        Plugin.Logger.LogInfo($"Blocking game input works (first blocked: {binding.Name}).");
                    }
                }
            }
            catch (Exception)
            {
                // Input filtering must never break the game's input.
            }
        }

        private static bool ShouldBlock(MoonInput.Binding binding)
        {
            RefreshCache();
            if (Current == Level.Everything)
                return true;
            if (Current == Level.Clicks && IsClickOrMenuBinding(binding))
                return true;
            return CtrlHeld() && UsesHotkey(binding);
        }

        // The player can rebind keys, so the cached bindings are rebuilt when the game's bindings version changes.
        private static void RefreshCache()
        {
            var version = MoonInput._BindingsVersion_k__BackingField;
            if (version == cachedBindingsVersion && clickBindings.Count > 0)
                return;
            cachedBindingsVersion = version;
            bindingKeys.Clear();
            clickBindings.Clear();
            // Mouse buttons, tool keys and the keys the mod uses while active (Enter, Escape).
            var blocked = new[]
            {
                MoonInput.Use, MoonInput.Secondary, MoonInput.Action, MoonInput.BuildMenu, MoonInput.PickPiece, MoonInput.Chat,
                MoonInput.Pause, MoonInput.Back, MoonInput.Remove, MoonInput.MoveMode, MoonInput.Belt,
            };
            foreach (var binding in blocked)
            {
                if (binding != null)
                    clickBindings.Add(binding.Pointer);
            }
        }

        private static bool IsClickOrMenuBinding(MoonInput.Binding binding) => clickBindings.Contains(binding.Pointer);

        private static bool UsesHotkey(MoonInput.Binding binding)
        {
            var pointer = binding.Pointer;
            if (!bindingKeys.TryGetValue(pointer, out var keys))
            {
                var stored = binding.keys;
                keys = stored == null ? Array.Empty<Key>() : new Key[stored.Length];
                for (var index = 0; index < keys.Length; index++)
                    keys[index] = stored[index];
                bindingKeys[pointer] = keys;
            }
            foreach (var key in keys)
            {
                if (key == Key.LeftCtrl || key == Key.RightCtrl)
                    return false;
            }
            foreach (var key in keys)
            {
                if (HotkeyKeys.Contains(key))
                    return true;
            }
            return false;
        }

        private static bool CtrlHeld()
        {
            var keyboard = Keyboard._current_k__BackingField;
            return keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
        }
    }
}
