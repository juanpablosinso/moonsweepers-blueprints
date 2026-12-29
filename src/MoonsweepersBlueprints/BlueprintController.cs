using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.Attributes;
using MoonCleaners;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Modes, hotkeys and on-screen help.
    // Ctrl+C selects platforms and saves them, Ctrl+V places a blueprint, Ctrl+B opens the library.
    public class BlueprintController : MonoBehaviour
    {
        private enum Mode { Off, Selecting, Naming, Placing, Building, Library }
        private const int NoStructure = 0;

        private readonly GameAccess game = new GameAccess();
        private Visuals visuals;
        private Hud hud;
        private SelectionTool selection;
        private Library library;
        private Mode mode = Mode.Off;
        private bool hotkeysRegistered;

        private Blueprint current;
        private Blueprint unsaved;
        private readonly TextPrompt namePrompt = new TextPrompt();
        private double currentPrice;
        private int rotationSteps;
        private float nextPreviewUpdate;
        private bool previewValid;
        private Vector3 previewPosition;
        private Quaternion previewRotation;
        private int previewTarget;

        private BlueprintPaste paste;
        private string message = "";
        private float messageUntil;

        public BlueprintController(IntPtr pointer) : base(pointer) { }

        public void Update()
        {
            var levelBefore = BlockLevel(mode);
            try
            {
                Tick();
            }
            catch (Exception error)
            {
                Plugin.Logger.LogError(error);
                Say("Error.\nSee the BepInEx log.");
                paste = null;
                SwitchTo(Mode.Off);
            }
            // The game may read input after the mod in the same frame. The stronger of both levels
            // keeps e.g. the Escape that closed the library from also opening the pause menu.
            var levelAfter = BlockLevel(mode);
            InputBlocker.Current = levelAfter > levelBefore ? levelAfter : levelBefore;
            if (levelBefore != InputBlocker.Level.None && Keys.Escape)
                InputBlocker.SwallowEscapeUntilFrame = Time.frameCount + 2;
            UpdateTypingFlag();
        }

        private bool typingSetByMod;

        // Player movement reads WASD directly, not through the key bindings. The game's own "typing"
        // flag (used by its chat) stops that, so it is set while a blueprint name is typed.
        private void UpdateTypingFlag()
        {
            // Also while Ctrl is held for a hotkey in copy mode, so Ctrl+S does not walk backwards.
            var wanted = mode == Mode.Naming
                || (mode == Mode.Selecting && Keys.Ctrl)
                || (mode == Mode.Library && library != null && library.Renaming);
            try
            {
                // Set every frame, in case the game recalculates the flag itself.
                if (wanted)
                {
                    MoonInput.typing = true;
                    typingSetByMod = true;
                }
                else if (!wanted && typingSetByMod)
                {
                    MoonInput.typing = false;
                    MoonInput.typingEndedFrame = Time.frameCount;
                    typingSetByMod = false;
                }
            }
            catch (Exception error)
            {
                Plugin.Logger.LogWarning("Could not set the game's typing flag: " + error.Message);
                typingSetByMod = false;
            }
        }

        private static InputBlocker.Level BlockLevel(Mode value) =>
            value == Mode.Off ? InputBlocker.Level.None
            : value == Mode.Library || value == Mode.Naming ? InputBlocker.Level.Everything
            : InputBlocker.Level.Clicks;

        private void Tick()
        {
            if (visuals == null)
            {
                visuals = new Visuals(game);
                hud = new Hud(game);
                selection = new SelectionTool(game, visuals);
                library = new Library(game);
            }
            game.Refresh();
            if (!game.Ready || Keys.Keyboard == null)
            {
                if (mode != Mode.Off)
                    SwitchTo(Mode.Off);
                hud.Show(new List<string>());
                return;
            }
            if (!hotkeysRegistered)
            {
                hotkeysRegistered = true;
                Keys.RegisterHotkey(Plugin.Settings.CopyKey.Value);
                Keys.RegisterHotkey(Plugin.Settings.SaveKey.Value);
                Keys.RegisterHotkey(Plugin.Settings.PasteKey.Value);
                Keys.RegisterHotkey(Plugin.Settings.LibraryKey.Value);
            }

            switch (mode)
            {
                case Mode.Off: UpdateOff(); break;
                case Mode.Selecting: UpdateSelecting(); break;
                case Mode.Naming: UpdateNaming(); break;
                case Mode.Placing: UpdatePlacing(); break;
                case Mode.Building: UpdateBuilding(); break;
                case Mode.Library: UpdateLibrary(); break;
            }
            hud.Show(HudLines());
        }

        private void UpdateOff()
        {
            var settings = Plugin.Settings;
            if (Keys.Hotkey(settings.CopyKey.Value))
                SwitchTo(Mode.Selecting);
            else if (Keys.Hotkey(settings.PasteKey.Value))
                StartPlacing(current ?? NewestBlueprint());
            else if (Keys.Hotkey(settings.LibraryKey.Value))
                OpenLibrary();
        }

        private void UpdateSelecting()
        {
            var settings = Plugin.Settings;
            if (Keys.Hotkey(settings.SaveKey.Value))
            {
                StartNaming();
                return;
            }
            if (Keys.Escape || Keys.RightClick || Keys.Hotkey(settings.CopyKey.Value))
            {
                SwitchTo(Mode.Off);
                return;
            }
            if (Keys.Hotkey(settings.PasteKey.Value))
            {
                StartPlacing(current ?? NewestBlueprint());
                return;
            }
            if (Keys.Hotkey(settings.LibraryKey.Value))
            {
                OpenLibrary();
                return;
            }
            var result = selection.Update();
            if (result != null)
                Say(result);
        }

        // The selection is captured right away, so it does not change while the name is typed.
        private void StartNaming()
        {
            if (selection.Selected.Count == 0)
            {
                Say("Select platforms first.");
                return;
            }
            unsaved = BlueprintCapture.Capture(game, selection.Selected, out var captureMessage);
            if (unsaved == null)
            {
                Say(captureMessage);
                return;
            }
            namePrompt.Start($"Blueprint {BlueprintStore.ListFiles().Count + 1}");
            SwitchTo(Mode.Naming);
        }

        private void UpdateNaming()
        {
            var result = namePrompt.Update();
            if (result == TextPrompt.Result.Cancelled)
            {
                unsaved = null;
                SwitchTo(Mode.Selecting);
            }
            else if (result == TextPrompt.Result.Confirmed)
            {
                unsaved.Name = namePrompt.Text.Trim();
                BlueprintStore.Save(unsaved);
                current = unsaved;
                unsaved = null;
                Say($"Saved as {current.Name}.\nCtrl+V to place.", 8f);
                SwitchTo(Mode.Off);
            }
        }

        private Blueprint NewestBlueprint()
        {
            foreach (var path in BlueprintStore.ListFiles())
            {
                try
                {
                    var blueprint = BlueprintStore.Load(path);
                    if (blueprint != null && blueprint.Pieces.Count > 0)
                        return blueprint;
                }
                catch (Exception error)
                {
                    Plugin.Logger.LogWarning($"Skipped invalid blueprint file {Path.GetFileName(path)}: {error.Message}");
                }
            }
            return null;
        }

        private void OpenLibrary()
        {
            library.Open();
            SwitchTo(Mode.Library);
        }

        private void UpdateLibrary()
        {
            var result = library.Update();
            if (library.Message != null)
                Say(library.Message);
            if (result == Library.Result.Close)
                SwitchTo(Mode.Off);
            else if (result == Library.Result.Chosen)
                StartPlacing(library.Chosen);
        }

        private void StartPlacing(Blueprint blueprint)
        {
            if (blueprint == null)
            {
                Say("No blueprint yet.\nCtrl+C on platforms creates one.");
                SwitchTo(Mode.Off);
                return;
            }
            current = blueprint;
            rotationSteps = 0;
            previewValid = false;
            currentPrice = BlueprintPaste.RequiredMoney(game, current);
            SwitchTo(Mode.Placing);
            visuals.ShowPreview(current);
        }

        private void UpdatePlacing()
        {
            var settings = Plugin.Settings;
            if (Keys.Escape || Keys.RightClick || Keys.Hotkey(settings.PasteKey.Value))
            {
                SwitchTo(Mode.Off);
                return;
            }
            if (Keys.Hotkey(settings.LibraryKey.Value))
            {
                OpenLibrary();
                return;
            }
            if (Keys.Hotkey(settings.CopyKey.Value))
            {
                SwitchTo(Mode.Selecting);
                return;
            }

            rotationSteps += Keys.WheelSteps;
            if (Keys.Pressed(settings.RotateRightKey.Value))
                rotationSteps++;
            if (Keys.Pressed(settings.RotateLeftKey.Value))
                rotationSteps--;

            if (Time.unscaledTime >= nextPreviewUpdate)
            {
                nextPreviewUpdate = Time.unscaledTime + 0.1f;
                previewValid = UpdatePreviewPose();
            }
            visuals.MovePreview(previewPosition, previewRotation, previewValid);

            if (previewValid && Keys.LeftClick)
                StartBuilding();
        }

        private bool UpdatePreviewPose()
        {
            if (current == null || !game.Aim(Plugin.Settings.AimReach.Value, out var hit))
                return false;
            var anchor = current.Pieces[current.AnchorIndex];
            // The game uses 0 for "no structure", e.g. a platform on the ground.
            var aimed = game.StructureAt(hit.collider);
            previewTarget = game.Structure(aimed) != null ? aimed : NoStructure;
            MoonWorld.StructurePlan plan;
            try
            {
                plan = game.World.PlanStructure(anchor.Kind, hit.point, 0f, previewTarget, false, 0f, 0, hit.normal);
            }
            catch (Exception)
            {
                return false;
            }
            if (plan == null)
                return false;
            var up = plan.rotation * Vector3.up;
            var planRotation = Quaternion.AngleAxis(rotationSteps * Plugin.Settings.RotationStepDegrees.Value, up) * plan.rotation;
            previewPosition = plan.position;
            previewRotation = planRotation;
            current.CalibrationFor(anchor.Kind)?.ToPose(plan.position, planRotation, out previewPosition, out previewRotation);
            return true;
        }

        private void StartBuilding()
        {
            var wallet = game.Wallet();
            if (wallet >= 0 && wallet < currentPrice)
            {
                Say($"Not enough money.\nNeeded: {currentPrice:N0} $\nAvailable: {wallet:N0} $", 8f);
                return;
            }
            visuals.HidePreview();
            paste = new BlueprintPaste(game, current, previewPosition, previewRotation, previewTarget);
            SwitchTo(Mode.Building);
        }

        private void UpdateBuilding()
        {
            if (Keys.Escape || Keys.RightClick)
                paste.Cancel();
            paste.Step();
            if (!paste.Finished)
                return;
            Say(paste.Status, 12f);
            paste = null;
            // Stay in placing mode, so the same blueprint can be placed again right away.
            StartPlacing(current);
        }

        private void SwitchTo(Mode next)
        {
            if (visuals != null)
            {
                visuals.HidePreview();
                var keepSelection = next == Mode.Selecting || next == Mode.Naming;
                if (!keepSelection)
                    selection.Clear();
                visuals.SyncSelection(keepSelection ? selection.Selected : new List<int>());
            }
            mode = next;
        }

        private void Say(string text, float seconds = 4f)
        {
            message = text;
            messageUntil = Time.unscaledTime + seconds;
        }

        [HideFromIl2Cpp]
        private List<string> HudLines()
        {
            var settings = Plugin.Settings;
            var saveKey = "Ctrl+" + Keys.Label(settings.SaveKey.Value);
            var libraryKey = "Ctrl+" + Keys.Label(settings.LibraryKey.Value);
            var lines = new List<string>();
            switch (mode)
            {
                case Mode.Selecting:
                    lines.Add("<b>BLUEPRINT COPY</b>");
                    lines.Add("Copies a platform and everything on it");
                    lines.Add("");
                    lines.Add($"{selection.Selected.Count} platforms selected");
                    lines.Add("");
                    lines.Add("Click: platform on/off");
                    lines.Add("Alt+click: all connected");
                    lines.Add("Shift+hold and look: box");
                    lines.Add($"{saveKey}: save");
                    lines.Add("Delete: clear");
                    lines.Add("Right click or Esc: cancel");
                    break;
                case Mode.Naming:
                    lines.Add("<b>SAVE BLUEPRINT</b>");
                    lines.Add(namePrompt.Line("Name"));
                    lines.Add("");
                    lines.Add("Enter: save");
                    lines.Add("Esc: back to selection");
                    break;
                case Mode.Placing:
                    lines.Add("<b>BLUEPRINT PLACE</b>");
                    lines.Add($"<noparse>{current?.Name}</noparse>");
                    lines.Add($"{current?.PlatformCount} platforms, {current?.Pieces.Count - current?.PlatformCount} objects, {current?.Belts.Count} belts");
                    lines.Add($"Cost: about {currentPrice:N0} $");
                    if (!previewValid)
                        lines.Add("<color=#FF6B5B>No valid spot in sight.</color>");
                    lines.Add("");
                    lines.Add("Click: build");
                    lines.Add("Wheel: rotate");
                    lines.Add($"{libraryKey}: library");
                    lines.Add("Right click or Esc: cancel");
                    break;
                case Mode.Building:
                    lines.Add("<b>BLUEPRINT</b>");
                    lines.Add(paste?.Status);
                    lines.Add("");
                    lines.Add("Right click or Esc: stop");
                    break;
                case Mode.Library:
                    lines.AddRange(library.Lines());
                    break;
            }
            if (Time.unscaledTime <= messageUntil && !string.IsNullOrEmpty(message))
                lines.Add(message);
            return lines;
        }
    }
}
