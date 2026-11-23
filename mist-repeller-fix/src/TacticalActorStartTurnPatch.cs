using System;
using HarmonyLib;
using PhoenixPoint.Tactical.Entities;

namespace MistRepellerFix
{
    /// <summary>
    /// Runs before TacticalActor.StartTurn's body. The body calls RestartAbilities (which
    /// calls TacticalAbility.StartTurn on every ability) and finishes with
    /// ApplyMistEffects. A prefix therefore removes mist before the will point change that
    /// ApplyMistEffects calculates for an actor standing in mist.
    ///
    /// The prefix never skips the original method.
    /// </summary>
    [HarmonyPatch(typeof(TacticalActor), "StartTurn")]
    internal static class TacticalActorStartTurnPatch
    {
        private static void Prefix(TacticalActor __instance)
        {
            try
            {
                MistRemoval.ApplyAtStartOfTurn(__instance);
            }
            catch (Exception ex)
            {
                Log.Error("Start-of-turn mist removal failed.", ex);
            }
        }
    }
}
