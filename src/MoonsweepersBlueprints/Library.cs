using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MoonsweepersBlueprints
{
    // The list of saved blueprints: choose one to place, rename or delete it.
    internal class Library
    {
        public enum Result { None, Close, Chosen }

        private const int VisibleRows = 12;

        private readonly GameAccess game;
        private readonly List<(string path, Blueprint blueprint, double price)> entries = new List<(string, Blueprint, double)>();
        private int selected;
        private bool renaming;
        private readonly TextPrompt renamePrompt = new TextPrompt();
        private bool deleteArmed;

        public Blueprint Chosen { get; private set; }
        public bool Renaming => renaming;
        public string Message { get; private set; }

        public Library(GameAccess game)
        {
            this.game = game;
        }

        public void Open()
        {
            entries.Clear();
            foreach (var path in BlueprintStore.ListFiles())
            {
                try
                {
                    var blueprint = BlueprintStore.Load(path);
                    if (blueprint != null && blueprint.Pieces.Count > 0)
                        entries.Add((path, blueprint, BlueprintPaste.RequiredMoney(game, blueprint)));
                }
                catch (Exception error)
                {
                    Plugin.Logger.LogWarning($"Skipped invalid blueprint file {Path.GetFileName(path)}: {error.Message}");
                }
            }
            selected = Math.Min(selected, Math.Max(entries.Count - 1, 0));
            renaming = false;
            deleteArmed = false;
            Chosen = null;
            Message = null;
        }

        public Result Update()
        {
            Message = null;
            if (renaming)
                return UpdateRenaming();

            var keyboard = Keys.Keyboard;
            if (Keys.Escape || Keys.RightClick || Keys.Hotkey(Plugin.Settings.LibraryKey.Value))
                return Result.Close;
            if (entries.Count == 0)
                return Result.None;

            var move = -Keys.WheelSteps;
            if (keyboard.upArrowKey.wasPressedThisFrame) move--;
            if (keyboard.downArrowKey.wasPressedThisFrame) move++;
            if (move != 0)
            {
                selected = Math.Clamp(selected + move, 0, entries.Count - 1);
                deleteArmed = false;
            }

            if (Keys.Enter || Keys.LeftClick || Keys.Hotkey(Plugin.Settings.PasteKey.Value))
            {
                Chosen = entries[selected].blueprint;
                return Result.Chosen;
            }
            if (keyboard.f2Key.wasPressedThisFrame)
            {
                renaming = true;
                renamePrompt.Start(entries[selected].blueprint.Name);
            }
            if (keyboard.deleteKey.wasPressedThisFrame)
                DeleteSelected();
            return Result.None;
        }

        private Result UpdateRenaming()
        {
            var result = renamePrompt.Update();
            if (result == TextPrompt.Result.None)
                return Result.None;
            renaming = false;
            if (result == TextPrompt.Result.Confirmed)
            {
                var name = renamePrompt.Text.Trim();
                var (path, blueprint, price) = entries[selected];
                var newPath = BlueprintStore.Rename(path, blueprint, name);
                entries[selected] = (newPath, blueprint, price);
                Message = $"Renamed to {name}";
            }
            return Result.None;
        }

        private void DeleteSelected()
        {
            if (!deleteArmed)
            {
                deleteArmed = true;
                return;
            }
            deleteArmed = false;
            var (path, blueprint, _) = entries[selected];
            BlueprintStore.Delete(path);
            entries.RemoveAt(selected);
            selected = Math.Clamp(selected, 0, Math.Max(entries.Count - 1, 0));
            Message = $"Deleted {blueprint.Name}";
        }

        public List<string> Lines()
        {
            var lines = new List<string> { "<b>BLUEPRINT LIBRARY</b>" };
            if (entries.Count == 0)
            {
                lines.Add("No blueprints saved yet.");
                lines.Add("Ctrl+C on platforms creates one.");
            }
            else
            {
                var first = Math.Clamp(selected - VisibleRows / 2, 0, Math.Max(entries.Count - VisibleRows, 0));
                if (first > 0)
                    lines.Add($"   ... {first} more");
                foreach (var index in Enumerable.Range(first, Math.Min(VisibleRows, entries.Count - first)))
                    lines.Add(Row(index));
                var below = entries.Count - first - VisibleRows;
                if (below > 0)
                    lines.Add($"   ... {below} more");
            }

            lines.Add("");
            if (renaming)
            {
                lines.Add(renamePrompt.Line("New name"));
                lines.Add("Enter: save");
                lines.Add("Esc: cancel");
            }
            else if (deleteArmed)
            {
                lines.Add("<color=#FF6B5B>Press Delete again to delete this blueprint.</color>");
            }
            else
            {
                lines.Add("Wheel or arrows: select");
                lines.Add("Click or Enter: place");
                lines.Add("F2: rename");
                lines.Add("Delete: delete");
                lines.Add("Right click or Esc: close");
            }
            return lines;
        }

        private string Row(int index)
        {
            var (_, blueprint, price) = entries[index];
            var text = $"<noparse>{blueprint.Name}</noparse>  <color=#A0A0A0>{blueprint.PlatformCount} pl, {blueprint.Pieces.Count - blueprint.PlatformCount} obj, {blueprint.Belts.Count} belts, ~{price:N0} $</color>";
            return index == selected ? $"<color=#FFD24D>> {text}</color>" : $"   {text}";
        }
    }
}
