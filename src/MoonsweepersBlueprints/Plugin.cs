using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace MoonsweepersBlueprints
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BasePlugin
    {
        public const string PluginGuid = "juanpablosinso.moonsweepers.blueprints";
        public const string PluginName = "Moonsweepers Blueprints";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Logger;
        internal static Settings Settings;
        internal static string BlueprintFolder;

        public override void Load()
        {
            Logger = Log;
            Settings = new Settings(Config);
            BlueprintFolder = Path.Combine(Paths.ConfigPath, "Blueprints");
            Directory.CreateDirectory(BlueprintFolder);

            var harmony = new Harmony(PluginGuid);
            Patch(harmony, typeof(InputBlocker), Settings.BlockGameInput.Value);
            Patch(harmony, typeof(GameBuildLogger), Settings.LogGameBuilds.Value);

            AddComponent<BlueprintController>();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded. Blueprints folder: {BlueprintFolder}");
        }

        // Each patch group is optional: a failing one is logged and the rest of the mod keeps working.
        private void Patch(Harmony harmony, Type patches, bool enabled)
        {
            if (!enabled)
                return;
            try
            {
                harmony.PatchAll(patches);
                Log.LogInfo($"Patches active: {patches.Name}");
            }
            catch (Exception error)
            {
                Log.LogWarning($"Could not apply {patches.Name}: {error.Message}");
            }
        }
    }

    internal class Settings
    {
        public readonly ConfigEntry<string> CopyKey;
        public readonly ConfigEntry<string> SaveKey;
        public readonly ConfigEntry<string> PasteKey;
        public readonly ConfigEntry<string> LibraryKey;
        public readonly ConfigEntry<string> RotateLeftKey;
        public readonly ConfigEntry<string> RotateRightKey;
        public readonly ConfigEntry<float> RotationStepDegrees;
        public readonly ConfigEntry<float> AimReach;
        public readonly ConfigEntry<float> RectangleSelectRange;
        public readonly ConfigEntry<int> MaxPreviewHolograms;
        public readonly ConfigEntry<float> BuildMillisecondsPerFrame;
        public readonly ConfigEntry<float> PositionTolerance;
        public readonly ConfigEntry<bool> BlockGameInput;
        public readonly ConfigEntry<bool> LogGameBuilds;

        public Settings(ConfigFile config)
        {
            const string keys = "Hotkeys";
            const string keyHint = "Used together with Ctrl. Name of a Keyboard key property of the Unity Input System, e.g. cKey, vKey, bKey.";
            CopyKey = config.Bind(keys, "Copy", "cKey", "Ctrl + this key: start selecting platforms, press again to cancel. " + keyHint);
            SaveKey = config.Bind(keys, "Save", "sKey", "Ctrl + this key while selecting: name and save the selection as blueprint. " + keyHint);
            PasteKey = config.Bind(keys, "Paste", "vKey", "Ctrl + this key: place the last copied or chosen blueprint. " + keyHint);
            LibraryKey = config.Bind(keys, "Library", "bKey", "Ctrl + this key: open or close the blueprint library. " + keyHint);
            RotateLeftKey = config.Bind(keys, "RotateLeft", "commaKey", "Rotate while placing, in addition to the mouse wheel (without Ctrl).");
            RotateRightKey = config.Bind(keys, "RotateRight", "periodKey", "Rotate while placing, in addition to the mouse wheel (without Ctrl).");

            RotationStepDegrees = config.Bind("Placement", "RotationStepDegrees", 90f, "Rotation per mouse wheel step.");
            AimReach = config.Bind("Placement", "AimReach", 250f, "How far you can aim at platforms, in metres.");
            RectangleSelectRange = config.Bind("Placement", "RectangleSelectRange", 150f, "Platforms farther away than this are ignored by the rectangle selection, in metres.");
            MaxPreviewHolograms = config.Bind("Placement", "MaxPreviewHolograms", 300, "Upper limit for preview holograms. Larger blueprints only preview the platforms.");
            BuildMillisecondsPerFrame = config.Bind("Placement", "BuildMillisecondsPerFrame", 8f, "Time per frame the mod spends on building, keeps the game responsive.");
            PositionTolerance = config.Bind("Placement", "PositionTolerance", 0.6f, "Maximum distance in metres between blueprint position and the position the game snaps to.");

            BlockGameInput = config.Bind("Input", "BlockGameInput", true, "While a blueprint mode is active, mouse clicks, Enter and Escape only act on the blueprint and not on the game.");

            LogGameBuilds = config.Bind("Debug", "LogGameBuilds", false, "Write normal builds of the game to the BepInEx log. Helps to analyse placement problems.");
        }
    }
}
