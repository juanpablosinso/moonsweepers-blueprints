using System;
using System.Collections.Generic;
using System.Linq;
using MoonCleaners;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Turns selected platforms, everything standing on them and the belts between them into a blueprint.
    internal static class BlueprintCapture
    {
        private const int MaxSupportDepth = 12;
        private const float MachineAttachMargin = 1.5f;
        private const float PlatformEdgeMargin = 0.75f;
        private const float MaxCalibrationDistance = 3f;
        private const float MaxCalibrationAngle = 30f;

        private class CapturedPiece
        {
            public MoonDepotSnapshot Record;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool IsPlatform;
            public int Depth;
        }

        public static Blueprint Capture(GameAccess game, IList<int> selectedPlatforms, out string message)
        {
            message = null;
            var world = game.World;
            var selected = new HashSet<int>(selectedPlatforms);
            var anchorId = selectedPlatforms[0];

            var records = new Dictionary<int, MoonDepotSnapshot>();
            foreach (var entry in world.depots)
                records[entry.Key] = entry.Value;

            // Collect every structure whose chain of supports ends on a selected platform.
            var captured = new Dictionary<int, CapturedPiece>();
            foreach (var record in records.Values)
            {
                var depth = DepthOnSelection(record, selected, records);
                if (depth < 0)
                    continue;
                game.Pose(record, out var position, out var rotation);
                captured[record.id] = new CapturedPiece
                {
                    Record = record,
                    Position = position,
                    Rotation = rotation,
                    IsPlatform = selected.Contains(record.id),
                    Depth = depth,
                };
            }

            if (!captured.ContainsKey(anchorId))
            {
                message = "Anchor platform not found.";
                return null;
            }

            var anchor = captured[anchorId];
            LogFrameCheck(game, anchor);
            var anchorInverse = Quaternion.Inverse(anchor.Rotation);

            // Order: platforms and their supports first, then by distance to the anchor, so neighbours can snap.
            var ordered = captured.Values
                .OrderBy(piece => piece.Depth)
                .ThenBy(piece => piece.Record.id == anchorId ? 0 : 1)
                .ThenBy(piece => (piece.Position - anchor.Position).sqrMagnitude)
                .ToList();
            var indexById = new Dictionary<int, int>();
            for (var index = 0; index < ordered.Count; index++)
                indexById[ordered[index].Record.id] = index;

            var blueprint = new Blueprint
            {
                Name = $"blueprint_{DateTime.Now:yyyyMMdd_HHmmss}_{selected.Count}p",
                Created = DateTime.Now.ToString("s"),
                AnchorIndex = 0,
            };

            foreach (var piece in ordered)
            {
                var record = piece.Record;
                var supportIndex = indexById.TryGetValue(record.support, out var index) ? index : -1;
                var price = game.StructurePrice(record.kind);
                blueprint.Pieces.Add(new BlueprintPiece
                {
                    OriginalId = record.id,
                    Kind = record.kind,
                    DisplayName = game.DisplayName(record.kind),
                    IsPlatform = piece.IsPlatform,
                    Style = record.style,
                    SupportIndex = supportIndex,
                    OriginalSupport = record.support,
                    Depth = piece.Depth,
                    Position = VectorData.Write(anchorInverse * (piece.Position - anchor.Position)),
                    Rotation = VectorData.Write(anchorInverse * piece.Rotation),
                    Price = price,
                });
                blueprint.CapturedPrice += price;
            }

            foreach (var group in ordered.GroupBy(piece => piece.Record.kind))
                Calibrate(game, blueprint, group.First());

            var skippedBelts = 0;
            foreach (var entry in world.conveyors)
            {
                var belt = entry.Value;
                var start = FindEnd(game, ordered, belt.start, belt.startDirection, PortMachine(game, belt.start, true));
                var end = FindEnd(game, ordered, belt.end, belt.endDirection, PortMachine(game, belt.end, false));
                if (start == null && end == null)
                    continue;
                if (start == null || end == null)
                {
                    skippedBelts++;
                    continue;
                }

                var blueprintBelt = new BlueprintBelt
                {
                    WorldStart = belt.start,
                    WorldEnd = belt.end,
                    OriginalId = belt.id,
                    Kind = belt.kind,
                    Mark = belt.mark,
                    Start = start,
                    End = end,
                    Price = game.BeltPrice(belt),
                };
                var viaCount = belt.ViaCount;
                if (viaCount > 0)
                {
                    var via = world.WorldVia(belt);
                    var viaDirections = belt.viaDirections;
                    for (var viaIndex = 0; viaIndex < viaCount && viaIndex < via.Length; viaIndex++)
                    {
                        blueprintBelt.Via.Add(VectorData.Write(anchorInverse * (via[viaIndex] - anchor.Position)));
                        var direction = viaDirections != null && viaIndex < viaDirections.Length ? viaDirections[viaIndex] : Vector3.zero;
                        blueprintBelt.ViaDirections.Add(VectorData.Write(anchorInverse * direction));
                    }
                }
                blueprint.Belts.Add(blueprintBelt);
                blueprint.CapturedPrice += blueprintBelt.Price;
            }

            LinkJoinedBelts(blueprint.Belts);
            blueprint.Belts = OrderByJoins(blueprint.Belts);

            message = $"{selected.Count} platforms, {blueprint.Pieces.Count - selected.Count} objects, {blueprint.Belts.Count} belts captured";
            if (skippedBelts > 0)
                message += $", {skippedBelts} belts leaving the selection skipped";
            Plugin.Logger.LogInfo($"Captured blueprint '{blueprint.Name}': {message}.");
            return blueprint;
        }

        private const float JoinDistance = 0.05f;

        // A belt that starts where another one ends (a bend or a chain) joins that belt, not a machine.
        private static void LinkJoinedBelts(List<BlueprintBelt> belts)
        {
            for (var index = 0; index < belts.Count; index++)
            {
                for (var other = 0; other < belts.Count; other++)
                {
                    if (other == index)
                        continue;
                    if ((belts[index].WorldStart - belts[other].WorldEnd).magnitude < JoinDistance)
                    {
                        belts[index].Start.JoinedBeltIndex = other;
                        belts[index].Start.AtMachine = false;
                    }
                    if ((belts[index].WorldEnd - belts[other].WorldStart).magnitude < JoinDistance)
                    {
                        belts[index].End.JoinedBeltIndex = other;
                        belts[index].End.AtMachine = false;
                    }
                }
            }
        }

        // Belts are built after the belts they join at their start, so the joined belt exists already.
        private static List<BlueprintBelt> OrderByJoins(List<BlueprintBelt> belts)
        {
            var ordered = new List<BlueprintBelt>();
            var remaining = Enumerable.Range(0, belts.Count).ToList();
            while (remaining.Count > 0)
            {
                // A belt is ready when the belt it starts from is already ordered. Loops fall back to the first remaining belt.
                var position = remaining.FindIndex(index => !remaining.Contains(belts[index].Start.JoinedBeltIndex));
                var ready = remaining[Math.Max(position, 0)];
                remaining.Remove(ready);
                ordered.Add(belts[ready]);
            }
            // Join indexes refer to the old order, translate them to the new one.
            var newIndex = ordered.Select(belt => belts.IndexOf(belt)).ToList();
            foreach (var belt in ordered)
            {
                if (belt.Start.JoinedBeltIndex >= 0)
                    belt.Start.JoinedBeltIndex = newIndex.IndexOf(belt.Start.JoinedBeltIndex);
                if (belt.End.JoinedBeltIndex >= 0)
                    belt.End.JoinedBeltIndex = newIndex.IndexOf(belt.End.JoinedBeltIndex);
            }
            return ordered;
        }

        private static void Calibrate(GameAccess game, Blueprint blueprint, CapturedPiece piece)
        {
            var plan = PlacementSearch.Best(game, piece.Record.kind, piece.Position, piece.Rotation,
                new[] { piece.Record.support }, out var distance, out var angle);
            if (plan == null || distance > MaxCalibrationDistance || angle > MaxCalibrationAngle)
            {
                Plugin.Logger.LogWarning($"Calibration {game.DisplayName(piece.Record.kind)} (kind {piece.Record.kind}): no usable plan " +
                    $"(distance {(plan == null ? -1 : distance):F2} m, angle {(plan == null ? -1 : angle):F0} degrees), using the stored pose directly.");
                return;
            }
            var planInverse = Quaternion.Inverse(plan.rotation);
            blueprint.Calibrations.Add(new KindCalibration
            {
                Kind = piece.Record.kind,
                Offset = VectorData.Write(planInverse * (piece.Position - plan.position)),
                RotationOffset = VectorData.Write(planInverse * piece.Rotation),
                SearchDistance = distance,
                SearchAngle = angle,
            });
            Plugin.Logger.LogInfo($"Calibration {game.DisplayName(piece.Record.kind)} (kind {piece.Record.kind}, support {piece.Record.support}): " +
                $"plan differs {distance:F3} m and {angle:F1} degrees from the stored pose.");
        }

        private static int DepthOnSelection(MoonDepotSnapshot record, HashSet<int> selected, Dictionary<int, MoonDepotSnapshot> records)
        {
            var current = record;
            for (var depth = 0; depth < MaxSupportDepth && current != null; depth++)
            {
                if (selected.Contains(current.id))
                    return depth;
                if (current.support == current.id || !records.TryGetValue(current.support, out current))
                    return -1;
            }
            return -1;
        }

        // The game knows which machine port a point belongs to: belts start at outputs and end at inputs.
        private static int PortMachine(GameAccess game, Vector3 point, bool output)
        {
            try
            {
                if (output)
                    return game.World.MachineOutputAt(point, out var machine) ? machine : -1;
                return game.World.MachineInputAt(point, out var record, out _) && record != null ? record.id : -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        // The end is stored relative to the attached machine, otherwise to the nearest piece around it,
        // so it follows that piece if it snaps slightly differently.
        private static BeltEnd FindEnd(GameAccess game, List<CapturedPiece> ordered, Vector3 point, Vector3 direction, int portMachine)
        {
            var portIndex = ordered.FindIndex(piece => piece.Record.id == portMachine);
            if (portIndex >= 0)
                return MakeEnd(ordered, portIndex, true, point, direction);
            if (portMachine >= 0)
                return null;

            var bestIndex = -1;
            var bestDistance = float.MaxValue;
            for (var index = 0; index < ordered.Count; index++)
            {
                var piece = ordered[index];
                if (piece.IsPlatform)
                    continue;
                if (!game.InsideFootprint(piece.Record.kind, piece.Position, piece.Rotation, point, MachineAttachMargin))
                    continue;
                var distance = (piece.Position - point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = index;
                }
            }

            if (bestIndex < 0)
            {
                for (var index = 0; index < ordered.Count; index++)
                {
                    var piece = ordered[index];
                    if (piece.IsPlatform && game.InsideFootprint(piece.Record.kind, piece.Position, piece.Rotation, point, PlatformEdgeMargin))
                    {
                        bestIndex = index;
                        break;
                    }
                }
            }
            return bestIndex < 0 ? null : MakeEnd(ordered, bestIndex, false, point, direction);
        }

        private static BeltEnd MakeEnd(List<CapturedPiece> ordered, int pieceIndex, bool atMachine, Vector3 point, Vector3 direction)
        {
            var reference = ordered[pieceIndex];
            var inverse = Quaternion.Inverse(reference.Rotation);
            return new BeltEnd
            {
                PieceIndex = pieceIndex,
                AtMachine = atMachine,
                LocalPosition = VectorData.Write(inverse * (point - reference.Position)),
                LocalDirection = VectorData.Write(inverse * direction),
            };
        }

        // Structure poses and belt records could use different frames. Log both once so a mismatch is visible.
        private static void LogFrameCheck(GameAccess game, CapturedPiece anchor)
        {
            var record = anchor.Record;
            var stored = new Vector3(record.x, record.y, record.z);
            var worldTransform = game.World.transform;
            Plugin.Logger.LogInfo(
                $"Frame check: pose {anchor.Position} stored {stored} difference {(anchor.Position - stored).magnitude:F3} m, " +
                $"world transform at {worldTransform.position} rotation {worldTransform.rotation.eulerAngles}");
        }
    }
}
