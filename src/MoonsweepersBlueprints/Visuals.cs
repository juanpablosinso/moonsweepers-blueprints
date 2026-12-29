using System.Collections.Generic;
using MoonCleaners;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Outlines for selected platforms and holograms for the paste preview.
    internal class Visuals
    {
        private static readonly Color SelectionColor = new Color(0.2f, 0.85f, 1f, 1f);
        private static readonly Color BeltColor = new Color(1f, 0.75f, 0.2f, 1f);

        private readonly GameAccess game;
        private readonly Dictionary<int, LineRenderer> outlines = new Dictionary<int, LineRenderer>();
        private readonly List<(GameObject view, Vector3 position, Quaternion rotation)> holograms = new List<(GameObject, Vector3, Quaternion)>();
        private readonly List<(LineRenderer line, BlueprintBelt belt)> beltLines = new List<(LineRenderer, BlueprintBelt)>();
        private Blueprint previewBlueprint;

        public Visuals(GameAccess game)
        {
            this.game = game;
        }

        private bool broken;

        // Visual helpers are optional: on errors they switch off and the mod keeps working.
        private void Guarded(System.Action action)
        {
            if (broken)
                return;
            try
            {
                action();
            }
            catch (System.Exception error)
            {
                broken = true;
                Plugin.Logger.LogError("Outlines and preview disabled: " + error);
            }
        }

        private Material LineMaterial()
        {
            var builder = game.Builder;
            if (builder != null && builder.footprint != null && builder.footprint.sharedMaterial != null)
                return builder.footprint.sharedMaterial;
            if (builder != null && builder.markerMaterial != null)
                return builder.markerMaterial;
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            return shader != null ? new Material(shader) : null;
        }

        private LineRenderer NewLine(string name, Color color, float width)
        {
            var holder = new GameObject(name);
            var line = holder.AddComponent<LineRenderer>();
            line.sharedMaterial = LineMaterial();
            line.startColor = color;
            line.endColor = color;
            line.startWidth = width;
            line.endWidth = width;
            line.useWorldSpace = true;
            return line;
        }

        public void SyncSelection(IReadOnlyCollection<int> selected) => Guarded(() => SyncSelectionNow(selected));

        private void SyncSelectionNow(IReadOnlyCollection<int> selected)
        {
            var stale = new List<int>();
            foreach (var id in outlines.Keys)
                if (!Contains(selected, id))
                    stale.Add(id);
            foreach (var id in stale)
            {
                Object.Destroy(outlines[id].gameObject);
                outlines.Remove(id);
            }

            foreach (var id in selected)
            {
                var record = game.Structure(id);
                if (record == null)
                    continue;
                if (!outlines.TryGetValue(id, out var line))
                {
                    line = NewLine("BlueprintSelection_" + id, SelectionColor, 0.12f);
                    line.loop = true;
                    outlines[id] = line;
                }
                game.Pose(record, out var position, out var rotation);
                var half = game.HalfFootprint(record.kind);
                var lift = rotation * Vector3.up * 0.25f;
                line.positionCount = 4;
                line.SetPosition(0, position + lift + rotation * new Vector3(-half.x, 0f, -half.y));
                line.SetPosition(1, position + lift + rotation * new Vector3(half.x, 0f, -half.y));
                line.SetPosition(2, position + lift + rotation * new Vector3(half.x, 0f, half.y));
                line.SetPosition(3, position + lift + rotation * new Vector3(-half.x, 0f, half.y));
            }
        }

        private static bool Contains(IReadOnlyCollection<int> collection, int value)
        {
            foreach (var item in collection)
                if (item == value)
                    return true;
            return false;
        }

        public void ShowPreview(Blueprint blueprint) => Guarded(() => ShowPreviewNow(blueprint));

        private void ShowPreviewNow(Blueprint blueprint)
        {
            HidePreview();
            previewBlueprint = blueprint;
            var material = game.Builder != null ? game.Builder.ghostMaterial : null;
            var limit = Plugin.Settings.MaxPreviewHolograms.Value;
            var platformsOnly = blueprint.Pieces.Count > limit;
            foreach (var piece in blueprint.Pieces)
            {
                if (holograms.Count >= limit || (platformsOnly && !piece.IsPlatform))
                    continue;
                var definition = game.Definition(piece.Kind);
                if (definition == null)
                    continue;
                GameObject view = null;
                try
                {
                    view = MoonDepotBuilder.MakeHologram(definition, material != null ? material : definition.previewMaterial);
                }
                catch (System.Exception error)
                {
                    Plugin.Logger.LogWarning($"No hologram for {piece.DisplayName}: {error.Message}");
                }
                if (view == null)
                    continue;
                foreach (var collider in view.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                holograms.Add((view, VectorData.ReadVector(piece.Position), VectorData.ReadRotation(piece.Rotation)));
            }
            if (!platformsOnly)
            {
                foreach (var belt in blueprint.Belts)
                    beltLines.Add((NewLine("BlueprintBelt_" + belt.OriginalId, BeltColor, 0.2f), belt));
            }
        }

        public void MovePreview(Vector3 anchorPosition, Quaternion anchorRotation, bool visible) => Guarded(() => MovePreviewNow(anchorPosition, anchorRotation, visible));

        private void MovePreviewNow(Vector3 anchorPosition, Quaternion anchorRotation, bool visible)
        {
            foreach (var (view, position, rotation) in holograms)
            {
                if (view == null)
                    continue;
                view.SetActive(visible);
                view.transform.SetPositionAndRotation(anchorPosition + anchorRotation * position, anchorRotation * rotation);
            }
            foreach (var (line, belt) in beltLines)
            {
                line.enabled = visible;
                if (!visible)
                    continue;
                var points = new List<Vector3> { EndPoint(belt.Start, anchorPosition, anchorRotation) };
                foreach (var via in belt.Via)
                    points.Add(anchorPosition + anchorRotation * VectorData.ReadVector(via));
                points.Add(EndPoint(belt.End, anchorPosition, anchorRotation));
                line.positionCount = points.Count;
                for (var index = 0; index < points.Count; index++)
                    line.SetPosition(index, points[index]);
            }
        }

        private Vector3 EndPoint(BeltEnd end, Vector3 anchorPosition, Quaternion anchorRotation)
        {
            var piece = previewBlueprint.Pieces[end.PieceIndex];
            var piecePosition = anchorPosition + anchorRotation * VectorData.ReadVector(piece.Position);
            var pieceRotation = anchorRotation * VectorData.ReadRotation(piece.Rotation);
            return piecePosition + pieceRotation * VectorData.ReadVector(end.LocalPosition) + pieceRotation * Vector3.up * 0.3f;
        }

        private LineRenderer box;

        public void ShowBox(Vector3[] corners) => Guarded(() =>
        {
            if (box == null)
            {
                box = NewLine("BlueprintSelectionBox", SelectionColor, 0.15f);
                box.loop = true;
            }
            box.enabled = true;
            box.positionCount = corners.Length;
            for (var index = 0; index < corners.Length; index++)
                box.SetPosition(index, corners[index]);
        });

        public void HideBox()
        {
            if (box != null)
                box.enabled = false;
        }

        public void HidePreview()
        {
            foreach (var (view, _, _) in holograms)
                if (view != null)
                    Object.Destroy(view);
            holograms.Clear();
            foreach (var (line, _) in beltLines)
                if (line != null)
                    Object.Destroy(line.gameObject);
            beltLines.Clear();
            previewBlueprint = null;
        }

        public void Clear()
        {
            HidePreview();
            HideBox();
            SyncSelection(new List<int>());
        }
    }
}
