using System.Collections.Generic;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Selecting platforms: click toggles the aimed platform, Alt+click adds all connected platforms,
    // Shift + hold left mouse and look across draws a box on the ground and adds every platform in it.
    internal class SelectionTool
    {
        private const float BoxHeight = 20f;
        private const float BoxMargin = 1f;

        private readonly GameAccess game;
        private readonly Visuals visuals;
        public readonly List<int> Selected = new List<int>();

        private bool dragging;
        private Vector3 boxStart;
        private Quaternion boxFrame;
        private Vector3 boxEnd;

        public SelectionTool(GameAccess game, Visuals visuals)
        {
            this.game = game;
            this.visuals = visuals;
        }

        // Returns a message for the player, or null.
        public string Update()
        {
            string message = null;
            if (Keys.Keyboard != null && Keys.Keyboard.deleteKey.wasPressedThisFrame)
            {
                Selected.Clear();
                message = "Selection cleared";
            }

            if (Keys.LeftClick)
            {
                if (Keys.Shift)
                    message = StartBox();
                else
                    message = ToggleAimed(Keys.Alt);
            }
            if (dragging)
            {
                if (game.Aim(Plugin.Settings.AimReach.Value, out var hit))
                    boxEnd = hit.point;
                visuals.ShowBox(BoxCorners());
                if (Keys.LeftReleased || !Keys.LeftHeld)
                    message = FinishBox();
            }

            Selected.RemoveAll(id => game.Structure(id) == null);
            visuals.SyncSelection(Selected);
            return message;
        }

        public void Clear()
        {
            Selected.Clear();
            dragging = false;
            visuals.HideBox();
        }

        private string ToggleAimed(bool addConnected)
        {
            var platform = AimedPlatform(out var message);
            if (platform < 0)
                return message;
            if (addConnected)
                return $"{AddConnectedPlatforms(platform)} connected platforms added ({Selected.Count} selected)";
            if (Selected.Remove(platform))
                return $"Platform removed ({Selected.Count} selected)";
            Selected.Add(platform);
            return $"Platform added ({Selected.Count} selected)";
        }

        private int AimedPlatform(out string message)
        {
            message = null;
            if (!game.Aim(Plugin.Settings.AimReach.Value, out var hit))
            {
                message = "No platform in sight";
                return -1;
            }
            var record = game.Structure(game.StructureAt(hit.collider));
            // Aiming at a machine selects the platform it stands on.
            for (var depth = 0; record != null && !game.IsPlatform(record.id) && depth < 12; depth++)
                record = game.Structure(record.support);
            if (record == null || !game.IsPlatform(record.id))
            {
                message = "That is not a platform";
                return -1;
            }
            return record.id;
        }

        private string StartBox()
        {
            if (!game.Aim(Plugin.Settings.AimReach.Value, out var hit))
                return "Aim at the ground or a platform to start the box";
            boxStart = boxEnd = hit.point;
            var up = hit.point.normalized;
            // Align the box with the aimed platform if there is one, otherwise with the view direction.
            var platform = game.Structure(game.StructureAt(hit.collider));
            if (platform != null && game.IsPlatform(platform.id))
            {
                game.Pose(platform, out _, out var rotation);
                boxFrame = rotation;
            }
            else
            {
                var forward = Vector3.ProjectOnPlane(game.ViewCamera().transform.forward, up);
                boxFrame = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward : Vector3.Cross(up, Vector3.right), up);
            }
            dragging = true;
            return null;
        }

        private string FinishBox()
        {
            dragging = false;
            visuals.HideBox();
            var (min, max) = BoxBounds();
            var added = 0;
            var inverse = Quaternion.Inverse(boxFrame);
            var range = Plugin.Settings.RectangleSelectRange.Value;
            foreach (var entry in game.World.depots)
            {
                if (!game.IsPlatform(entry.Key))
                    continue;
                game.Pose(entry.Value, out var position, out _);
                if ((position - boxStart).magnitude > range)
                    continue;
                var local = inverse * (position - boxStart);
                var inside = local.x >= min.x - BoxMargin && local.x <= max.x + BoxMargin
                    && local.z >= min.y - BoxMargin && local.z <= max.y + BoxMargin
                    && Mathf.Abs(local.y) <= BoxHeight;
                if (inside && !Selected.Contains(entry.Key))
                {
                    Selected.Add(entry.Key);
                    added++;
                }
            }
            return $"{added} platforms added ({Selected.Count} selected)";
        }

        private (Vector2 min, Vector2 max) BoxBounds()
        {
            var local = Quaternion.Inverse(boxFrame) * (boxEnd - boxStart);
            return (new Vector2(Mathf.Min(0f, local.x), Mathf.Min(0f, local.z)), new Vector2(Mathf.Max(0f, local.x), Mathf.Max(0f, local.z)));
        }

        private Vector3[] BoxCorners()
        {
            var (min, max) = BoxBounds();
            var lift = boxFrame * Vector3.up * 0.3f;
            return new[]
            {
                boxStart + lift + boxFrame * new Vector3(min.x, 0f, min.y),
                boxStart + lift + boxFrame * new Vector3(max.x, 0f, min.y),
                boxStart + lift + boxFrame * new Vector3(max.x, 0f, max.y),
                boxStart + lift + boxFrame * new Vector3(min.x, 0f, max.y),
            };
        }

        private int AddConnectedPlatforms(int startId)
        {
            var platforms = new Dictionary<int, (Vector3 position, float radius)>();
            foreach (var entry in game.World.depots)
            {
                if (!game.IsPlatform(entry.Key))
                    continue;
                game.Pose(entry.Value, out var position, out _);
                platforms[entry.Key] = (position, game.HalfFootprint(entry.Value.kind).magnitude);
            }

            var added = 0;
            var queue = new Queue<int>();
            queue.Enqueue(startId);
            var seen = new HashSet<int> { startId };
            while (queue.Count > 0 && seen.Count < 5000)
            {
                var id = queue.Dequeue();
                if (!Selected.Contains(id))
                {
                    Selected.Add(id);
                    added++;
                }
                var (position, radius) = platforms[id];
                foreach (var other in platforms)
                {
                    if (seen.Contains(other.Key))
                        continue;
                    if ((other.Value.position - position).magnitude <= (radius + other.Value.radius) * 1.05f)
                    {
                        seen.Add(other.Key);
                        queue.Enqueue(other.Key);
                    }
                }
            }
            return added;
        }
    }
}
