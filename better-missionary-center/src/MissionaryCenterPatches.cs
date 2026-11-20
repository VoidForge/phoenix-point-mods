using System;
using HarmonyLib;
using PhoenixPoint.Geoscape.Entities;
using PhoenixPoint.Geoscape.Entities.Sites;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// Takes over the missionary center share of the daily haven update.
    ///
    /// GeoHaven.UpdatePerDay does the drain twice: once inside GetPopulationChange, whose
    /// result is added to the missionary haven, and once inline through
    /// min(population, ceil(population * ZonesStats.PopulationDrainPart)), which is
    /// subtracted from every haven in range. Both read the same property, so a drain part of 0
    /// for the duration of one tick removes the base drain and leaves starvation untouched.
    /// Our amounts are then applied instead, and GetPopulationChange reports those same
    /// amounts so the panel and the movement agree.
    ///
    /// Priorities matter. Our prefixes run first, so TFTV's UpdatePerDay prefix reads a drain
    /// part of 0 and returns without applying its own drain, and our GetPopulationChange prefix
    /// returning false skips TFTV's replacement of that method. TFTV's per-pair guards still
    /// apply, because BaseDrainRate calls its CalculateDrainAmount.
    /// </summary>
    [HarmonyPatch(typeof(GeoHaven), "UpdatePerDay")]
    internal static class UpdatePerDayPatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void Prefix(GeoHaven __instance)
        {
            try
            {
                ImmigrationRun.Begin(__instance);
            }
            catch (Exception ex)
            {
                Log.Error("Could not prepare the missionary center immigration for this day.", ex);
                ImmigrationRun.Abort(__instance);
            }
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(GeoHaven __instance)
        {
            try
            {
                ImmigrationRun.Settle(__instance);
            }
            catch (Exception ex)
            {
                Log.Error("Could not move the immigrants out of the source havens.", ex);
                ImmigrationRun.Abort(__instance);
            }
        }

        /// <summary>
        /// Harmony runs finalizers when the body throws, but postfixes only on a normal return,
        /// so this is what settles a tick that failed after the population change.
        /// </summary>
        [HarmonyFinalizer]
        [HarmonyPriority(Priority.Last)]
        private static void Finalizer(GeoHaven __instance)
        {
            try
            {
                ImmigrationRun.Settle(__instance);
            }
            catch (Exception ex)
            {
                Log.Error("Could not settle the missionary center immigration after a failed day update.", ex);
                ImmigrationRun.Abort(__instance);
            }
        }
    }

    /// <summary>
    /// Reports starvation plus the mod's immigration total, so the haven details panel, the
    /// population breakdown tooltip and the daily population change all show the number
    /// that is actually applied. When another mod is applying its own drain in this tick the
    /// prefix steps aside and lets that mod report, which keeps the gain and the loss paired.
    /// </summary>
    [HarmonyPatch(typeof(GeoHaven), "GetPopulationChange")]
    internal static class GetPopulationChangePatch
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(GeoHaven __instance, HavenZonesStats.HavenOnlyOutput output, ref int __result)
        {
            int storedTotal;
            bool ownsTick = ImmigrationRun.TryGetTickTotal(__instance, out storedTotal);

            int starvation;
            bool starvationKnown = TryGetStarvation(__instance, output, out starvation);

            if (ownsTick)
            {
                // The game adds this value to the haven and the postfix charges the sources the
                // same total, so it is reported even when the starvation part could not be read.
                __result = -starvation + storedTotal;
                return false;
            }

            if (!starvationKnown)
            {
                return true;
            }

            if (ImmigrationRun.ShouldDeferToBaseGame(__instance))
            {
                // Another mod owns this tick and reports its own amount.
                return true;
            }

            try
            {
                __result = -starvation + ImmigrationRun.ProjectImmigration(__instance);
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("Could not report the missionary center immigration; the base game value is used.", ex);
                return true;
            }
        }

        private static bool TryGetStarvation(GeoHaven haven, HavenZonesStats.HavenOnlyOutput output, out int starvation)
        {
            starvation = 0;
            try
            {
                starvation = haven.GetDyingPopulation(output);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Could not read the starvation loss of a haven; it is reported as 0 for this call.", ex);
                return false;
            }
        }
    }

    /// <summary>
    /// Fallback suppression: reports PopulationDrainPart as 0 for a haven whose tick the mod is
    /// handling. The mod writes the property through its private setter as well, because a
    /// patched getter can be bypassed when the runtime inlines the property into its callers.
    /// </summary>
    [HarmonyPatch(typeof(HavenZonesStats), "get_PopulationDrainPart")]
    internal static class DrainPartSuppressionPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(HavenZonesStats __instance, ref float __result)
        {
            if (!ImmigrationRun.IsSuppressed(__instance))
            {
                return true;
            }

            __result = 0f;
            return false;
        }
    }
}
