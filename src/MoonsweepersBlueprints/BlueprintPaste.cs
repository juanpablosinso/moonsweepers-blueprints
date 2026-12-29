using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MoonCleaners;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Builds a blueprint piece by piece through the same calls the game uses for normal building,
    // so prices, validity checks and snapping stay those of the game.
    internal class BlueprintPaste
    {
        private const int NotBuilt = int.MinValue;
        // The game uses 0 for "no structure" and "no belt" (seen in its own build calls).
        private const int NoStructure = 0;
        private const float MaxAngleDegrees = 12f;

        private readonly GameAccess game;
        private readonly Blueprint blueprint;
        private readonly Vector3 anchorPosition;
        private readonly Quaternion anchorRotation;
        private readonly int anchorTarget;
        private readonly int[] newIds;
        private readonly int[] newBeltIds;
        private readonly HashSet<int> knownStructureIds = new HashSet<int>();
        private readonly List<string> failures = new List<string>();

        private int pieceIndex;
        private int beltIndex;
        private MoonWorld.StructurePlan currentPlan;
        private MoonWorld.DepotPlacementCheck currentCheck;
        private int beltsBuilt;
        private bool waitingForNewId;
        private int framesWaited;
        private const int MaxFramesForNewId = 30;

        public bool Finished { get; private set; }
        public int PiecesBuilt { get; private set; }
        public string Status { get; private set; } = "";

        public BlueprintPaste(GameAccess game, Blueprint blueprint, Vector3 anchorPosition, Quaternion anchorRotation, int anchorTarget)
        {
            this.game = game;
            this.blueprint = blueprint;
            this.anchorPosition = anchorPosition;
            this.anchorRotation = anchorRotation;
            this.anchorTarget = anchorTarget;
            newIds = Enumerable.Repeat(NotBuilt, blueprint.Pieces.Count).ToArray();
            newBeltIds = new int[blueprint.Belts.Count];
            foreach (var entry in game.World.depots)
                knownStructureIds.Add(entry.Key);
            Plugin.Logger.LogInfo($"Wallet before paste: {game.Wallet():N0}");
            Plugin.Logger.LogInfo($"Paste '{blueprint.Name}' at {anchorPosition} rotation {anchorRotation.eulerAngles}, anchor target {anchorTarget}.");
        }

        public static double RequiredMoney(GameAccess game, Blueprint blueprint)
        {
            return blueprint.Pieces.Sum(piece => game.StructurePrice(piece.Kind)) + blueprint.Belts.Sum(belt => belt.Price);
        }

        public void Cancel()
        {
            failures.Add("Cancelled by user");
            Finish();
        }

        public void Step()
        {
            if (Finished)
                return;
            var budget = Stopwatch.StartNew();
            var limit = Plugin.Settings.BuildMillisecondsPerFrame.Value;
            var waitForNextFrame = false;
            while (!Finished && !waitForNextFrame && budget.Elapsed.TotalMilliseconds < limit)
            {
                if (pieceIndex < blueprint.Pieces.Count)
                    waitForNextFrame = StepPiece();
                else if (beltIndex < blueprint.Belts.Count)
                    StepBelt();
                else
                    Finish();
            }
            if (!Finished)
                Status = $"Building: {pieceIndex}/{blueprint.Pieces.Count} objects, {beltIndex}/{blueprint.Belts.Count} belts";
        }

        // Returns true when the next step has to wait for the next frame.
        private bool StepPiece()
        {
            var piece = blueprint.Pieces[pieceIndex];

            if (waitingForNewId)
            {
                var id = FindNewStructure(piece.Kind, currentPlan.position);
                framesWaited++;
                if (id == NotBuilt && framesWaited < MaxFramesForNewId)
                    return true;
                if (id == NotBuilt)
                    Plugin.Logger.LogWarning($"Built {piece.DisplayName} but could not find its new id, pieces on it will be skipped.");
                newIds[pieceIndex] = id;
                waitingForNewId = false;
                NextPiece();
                return false;
            }

            if (currentCheck == null)
            {
                currentPlan = PlanPiece(pieceIndex, out var why);
                if (currentPlan != null)
                    currentCheck = game.World.BeginStructureCheck(currentPlan);
                if (currentCheck == null)
                {
                    Fail(piece, currentPlan == null ? why : "game did not start a placement check");
                    NextPiece();
                }
                return false;
            }

            if (!currentCheck.Done)
            {
                currentCheck.Advance(2.0);
                return false;
            }

            if (!currentCheck.Valid)
            {
                Fail(piece, "check failed: " + currentCheck.Reason);
                NextPiece();
                return false;
            }

            if (!BuildStructure(out var reason))
            {
                Fail(piece, reason);
                NextPiece();
                return false;
            }

            PiecesBuilt++;
            waitingForNewId = true;
            framesWaited = 0;
            return false;
        }

        // The game refuses pieces far away from the player ("Move closer to the build site").
        // Then the player is moved next to the piece for the duration of the build call and put back right after.
        private bool BuildStructure(out string reason)
        {
            if (game.World.TryBuildStructure(game.Walker, currentPlan, currentCheck, out reason))
                return true;
            if (reason == null || !reason.Contains("closer"))
                return false;

            var walkerTransform = game.Walker.transform;
            var originalPosition = walkerTransform.position;
            var up = currentPlan.rotation * Vector3.up;
            try
            {
                walkerTransform.position = currentPlan.position + up * 2f;
                var built = game.World.TryBuildStructure(game.Walker, currentPlan, currentCheck, out reason);
                Plugin.Logger.LogInfo($"Built with player moved next to the piece: {built} ({reason})");
                return built;
            }
            finally
            {
                walkerTransform.position = originalPosition;
            }
        }

        private void NextPiece()
        {
            currentPlan = null;
            currentCheck = null;
            pieceIndex++;
        }

        private MoonWorld.StructurePlan PlanPiece(int index, out string why)
        {
            why = null;
            var piece = blueprint.Pieces[index];
            var desiredPosition = anchorPosition + anchorRotation * VectorData.ReadVector(piece.Position);
            var desiredRotation = anchorRotation * VectorData.ReadRotation(piece.Rotation);

            var targets = new List<int>();
            if (index == blueprint.AnchorIndex)
            {
                targets.Add(anchorTarget);
            }
            else if (piece.SupportIndex >= 0)
            {
                var support = newIds[piece.SupportIndex];
                if (support == NotBuilt)
                {
                    why = "support was not built";
                    return null;
                }
                targets.Add(support);
            }
            else
            {
                targets.Add(piece.OriginalSupport);
                // The original support may be a structure outside the blueprint, then also try "no structure".
                if (piece.OriginalSupport != NoStructure)
                    targets.Add(NoStructure);
                targets.AddRange(NearbyBuiltPlatforms(desiredPosition, piece.Kind));
            }

            var calibration = blueprint.CalibrationFor(piece.Kind);
            if (calibration != null)
                calibration.ToPlan(desiredPosition, desiredRotation, out desiredPosition, out desiredRotation);

            var best = PlacementSearch.Best(game, piece.Kind, desiredPosition, desiredRotation, targets, out var distance, out var angle);
            var tolerance = Plugin.Settings.PositionTolerance.Value;
            if (best != null)
                Plugin.Logger.LogInfo($"Plan {piece.DisplayName} ({piece.OriginalId}): target {best.support}, off by {distance:F3} m and {angle:F1} degrees, free={best.free}");
            if (best == null)
            {
                why = "game returned no placement";
                return null;
            }
            if (distance > tolerance || angle > MaxAngleDegrees)
            {
                why = $"no matching placement (off by {distance:F2} m, {angle:F0} degrees)";
                return null;
            }
            return best;
        }

        private IEnumerable<int> NearbyBuiltPlatforms(Vector3 position, int kind)
        {
            var reach = game.HalfFootprint(kind).magnitude * 3f;
            for (var index = 0; index < newIds.Length; index++)
            {
                if (newIds[index] == NotBuilt || !blueprint.Pieces[index].IsPlatform)
                    continue;
                var record = game.Structure(newIds[index]);
                if (record == null)
                    continue;
                game.Pose(record, out var builtPosition, out _);
                if ((builtPosition - position).magnitude <= reach)
                    yield return newIds[index];
            }
        }

        private int FindNewStructure(int kind, Vector3 near)
        {
            var bestId = NotBuilt;
            var bestDistance = float.MaxValue;
            foreach (var entry in game.World.depots)
            {
                if (!knownStructureIds.Add(entry.Key))
                    continue;
                var record = entry.Value;
                if (record.kind != kind)
                    continue;
                game.Pose(record, out var position, out _);
                var distance = (position - near).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestId = entry.Key;
                }
            }
            return bestId;
        }

        private void StepBelt()
        {
            var thisBelt = beltIndex;
            var belt = blueprint.Belts[beltIndex];
            beltIndex++;
            try
            {
                if (!ResolveEnd(belt.Start, out var startPosition, out var startDirection, out var startStructure) ||
                    !ResolveEnd(belt.End, out var endPosition, out var endDirection, out var endStructure))
                {
                    failures.Add($"Belt {belt.OriginalId}: machine at one end was not built");
                    return;
                }

                var points = new List<(Vector3 position, Vector3 direction)> { (startPosition, startDirection) };
                for (var viaIndex = 0; viaIndex < belt.Via.Count; viaIndex++)
                {
                    var position = anchorPosition + anchorRotation * VectorData.ReadVector(belt.Via[viaIndex]);
                    var direction = anchorRotation * VectorData.ReadVector(belt.ViaDirections[viaIndex]);
                    points.Add((position, direction));
                }
                points.Add((endPosition, endDirection));

                var plans = new List<MoonWorld.ConveyorPlan>();
                for (var segment = 0; segment < points.Count - 1; segment++)
                {
                    var plan = new MoonWorld.ConveyorPlan
                    {
                        start = points[segment].position,
                        startDirection = points[segment].direction,
                        end = points[segment + 1].position,
                        endDirection = points[segment + 1].direction,
                        kind = belt.Kind,
                        mark = belt.Mark,
                    };
                    plan.startStructure = segment == 0 ? startStructure : NoStructure;
                    plan.endStructure = segment == points.Count - 2 ? endStructure : NoStructure;
                    if (segment == 0)
                        plan.startBelt = JoinedBelt(belt.Start);
                    if (segment == points.Count - 2)
                        plan.endBelt = JoinedBelt(belt.End);
                    plans.Add(plan);
                }

                string reason;
                bool built;
                var builtId = NoStructure;
                if (plans.Count == 1)
                {
                    built = game.World.TryBuildConveyor(game.Walker, plans[0], out reason, out builtId);
                }
                else
                {
                    var route = new Il2CppSystem.Collections.Generic.List<MoonWorld.ConveyorPlan>();
                    foreach (var plan in plans)
                        route.Add(plan);
                    built = BuildRoute(route, out reason, out builtId);
                }

                if (!built)
                {
                    // Second try: let the game route the belt between the two ends itself.
                    var direct = plans[0];
                    direct.end = endPosition;
                    direct.endDirection = endDirection;
                    direct.endStructure = endStructure;
                    var route = new Il2CppSystem.Collections.Generic.List<MoonWorld.ConveyorPlan>();
                    string routeReason = null;
                    if (game.World.RouteConveyor(game.Walker, direct, route) && route.Count > 0)
                        built = BuildRoute(route, out routeReason, out builtId);
                    if (!built)
                        reason = reason + (string.IsNullOrEmpty(routeReason) ? "" : " / " + routeReason);
                }

                if (built)
                {
                    beltsBuilt++;
                    newBeltIds[thisBelt] = builtId;
                }
                else
                    failures.Add($"Belt {belt.OriginalId}: {reason}");
            }
            catch (Exception error)
            {
                failures.Add($"Belt {belt.OriginalId}: error {error.Message}");
                Plugin.Logger.LogError(error);
            }
        }

        // The id of the last segment is kept, because a following belt joins at the end of the route.
        private bool BuildRoute(Il2CppSystem.Collections.Generic.List<MoonWorld.ConveyorPlan> route, out string reason, out int lastId)
        {
            var ids = new Il2CppSystem.Collections.Generic.List<int>();
            var built = game.World.TryBuildConveyorRoute(game.Walker, route.Cast<Il2CppSystem.Collections.Generic.IList<MoonWorld.ConveyorPlan>>(), out reason, ids);
            lastId = built && ids.Count > 0 ? ids.ToArray()[ids.Count - 1] : NoStructure;
            return built;
        }

        private int JoinedBelt(BeltEnd end)
        {
            if (end.JoinedBeltIndex < 0 || end.JoinedBeltIndex >= newBeltIds.Length)
                return NoStructure;
            return newBeltIds[end.JoinedBeltIndex];
        }

        private bool ResolveEnd(BeltEnd end, out Vector3 position, out Vector3 direction, out int structure)
        {
            position = direction = Vector3.zero;
            structure = NoStructure;
            var id = newIds[end.PieceIndex];
            var record = id == NotBuilt ? null : game.Structure(id);
            if (record == null)
                return false;
            game.Pose(record, out var piecePosition, out var pieceRotation);
            position = piecePosition + pieceRotation * VectorData.ReadVector(end.LocalPosition);
            direction = pieceRotation * VectorData.ReadVector(end.LocalDirection);
            if (end.AtMachine)
                structure = id;
            return true;
        }

        private void Fail(BlueprintPiece piece, string reason)
        {
            failures.Add($"{piece.DisplayName} ({piece.OriginalId}): {reason}");
        }

        private void Finish()
        {
            if (Finished)
                return;
            Finished = true;
            Status = $"Done: {PiecesBuilt}/{blueprint.Pieces.Count} objects, {beltsBuilt}/{blueprint.Belts.Count} belts built";
            if (failures.Count > 0)
                Status += $", {failures.Count} problems (see log)";
            Plugin.Logger.LogInfo(Status);
            foreach (var failure in failures)
                Plugin.Logger.LogWarning("  " + failure);
        }
    }

    // Asks the game for placements around the wanted pose and keeps the one closest to it.
    // This avoids relying on how the game interprets yaw and turn values.
    internal static class PlacementSearch
    {
        private static readonly float[] QuarterTurns = { 0f, 90f, 180f, 270f };

        public static MoonWorld.StructurePlan Best(GameAccess game, int kind, Vector3 position, Quaternion rotation,
            IEnumerable<int> targets, out float bestDistance, out float bestAngle)
        {
            MoonWorld.StructurePlan best = null;
            bestDistance = float.MaxValue;
            bestAngle = float.MaxValue;
            var bestScore = float.MaxValue;
            var up = rotation * Vector3.up;

            foreach (var target in targets.Distinct())
            {
                foreach (var free in new[] { false, true })
                {
                    var reference = Plan(game, kind, position, 0f, target, free, 0, up);
                    var yaws = new List<float>(QuarterTurns);
                    if (reference != null)
                    {
                        var delta = Vector3.SignedAngle(Flat(reference.rotation * Vector3.forward, up), Flat(rotation * Vector3.forward, up), up);
                        yaws.AddRange(new[] { delta, -delta, delta * Mathf.Deg2Rad, -delta * Mathf.Deg2Rad });
                    }
                    foreach (var yaw in yaws)
                    {
                        for (var turn = 0; turn < 4; turn++)
                        {
                            var plan = Plan(game, kind, position, yaw, target, free, turn, up);
                            if (plan == null)
                                continue;
                            var distance = (plan.position - position).magnitude;
                            var angle = Quaternion.Angle(plan.rotation, rotation);
                            var score = distance + angle / 30f + (free ? 0.05f : 0f);
                            if (score < bestScore)
                            {
                                bestScore = score;
                                best = plan;
                                bestDistance = distance;
                                bestAngle = angle;
                            }
                        }
                    }
                    if (best != null && bestDistance < 0.05f && bestAngle < 1f)
                        return best;
                }
            }
            return best;
        }

        private static MoonWorld.StructurePlan Plan(GameAccess game, int kind, Vector3 position, float yaw, int target, bool free, int turn, Vector3 up)
        {
            try
            {
                return game.World.PlanStructure(kind, position, yaw, target, free, 0f, turn, up);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Vector3 Flat(Vector3 direction, Vector3 up) => Vector3.ProjectOnPlane(direction, up).normalized;
    }
}
