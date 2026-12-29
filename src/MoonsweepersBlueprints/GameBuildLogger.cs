using System;
using HarmonyLib;
using MoonCleaners;

namespace MoonsweepersBlueprints
{
    // Logs what the game passes when the player builds normally. This shows the values the
    // game uses (support ids, turn, belt ends) and helps to fix placement problems of the mod.
    [HarmonyPatch]
    internal static class GameBuildLogger
    {
        [HarmonyPatch(typeof(MoonWorld), nameof(MoonWorld.TryBuildStructure))]
        [HarmonyPostfix]
        private static void AfterBuildStructure(MoonWorld.StructurePlan plan, bool __result, ref string reason)
        {
            try
            {
                if (plan == null)
                    return;
                Plugin.Logger.LogInfo(
                    $"[game build] structure kind={plan.kind} support={plan.support} position={plan.position} " +
                    $"rotation={plan.rotation.eulerAngles} snapped={plan.snapped} free={plan.free} cell={plan.cell} ok={__result} reason={reason}");
            }
            catch (Exception)
            {
                // Logging must never break building.
            }
        }

        [HarmonyPatch(typeof(MoonWorld), nameof(MoonWorld.TryBuildConveyor))]
        [HarmonyPostfix]
        private static void AfterBuildConveyor(MoonWorld.ConveyorPlan plan, bool __result, ref string reason)
        {
            try
            {
                if (plan == null)
                    return;
                Plugin.Logger.LogInfo(
                    $"[game build] belt kind={plan.kind} mark={plan.mark} start={plan.start} startDir={plan.startDirection} startUp={plan.startUp} " +
                    $"startStructure={plan.startStructure} startBelt={plan.startBelt} end={plan.end} endDir={plan.endDirection} endUp={plan.endUp} " +
                    $"endStructure={plan.endStructure} endBelt={plan.endBelt} replaces={plan.replaces} ok={__result} reason={reason}");
            }
            catch (Exception)
            {
                // Logging must never break building.
            }
        }
    }

}
