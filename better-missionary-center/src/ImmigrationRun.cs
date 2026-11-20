using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Geoscape.Entities;
using PhoenixPoint.Geoscape.Entities.Sites;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// Holds the immigration amounts for the GeoHaven.UpdatePerDay call that is running.
    ///
    /// The daily tick needs the same number in two places: GeoHaven.GetPopulationChange
    /// returns it and the game adds it to the missionary haven, and the postfix of
    /// UpdatePerDay has to take exactly that many people from each source haven. Both read
    /// the entry stored here.
    ///
    /// While an entry exists, PopulationDrainPart is 0 for that haven, which stops the base
    /// game (and TFTV) from applying its own drain in the same tick. The value is written
    /// through the private setter because a Harmony prefix on an auto-property getter can be
    /// defeated by the runtime inlining that getter into its callers. The getter is also
    /// patched, as a fallback for the case where the setter cannot be resolved.
    ///
    /// The sources are only charged when UpdatePerDay reported the immigration, which is what
    /// the GainReported flag records. That keeps the two sides paired when the body throws
    /// after the population change, and when another mod's prefix skips the body.
    /// </summary>
    internal static class ImmigrationRun
    {
        private sealed class Pair
        {
            internal GeoHaven Source;
            internal int Amount;
        }

        private sealed class Entry
        {
            internal HavenZonesStats Stats;
            internal float SavedDrainPart;
            internal int Total;
            internal List<Pair> Pairs;

            // Set by the GetPopulationChange replacement once it has returned the total. The
            // sources are charged only after that, so a tick that never reached the population
            // change does not drain anybody.
            internal bool GainReported;
        }

        private static readonly Dictionary<GeoHaven, Entry> Entries = new Dictionary<GeoHaven, Entry>();

        private static readonly HashSet<HavenZonesStats> SuppressedStats = new HashSet<HavenZonesStats>();

        private static readonly Action<HavenZonesStats, float> SetDrainPart = CreateDrainPartSetter();

        private static bool _setterFailureReported;

        private static bool _suppressedElsewhereReported;

        internal static bool IsSuppressed(HavenZonesStats stats)
        {
            return stats != null && SuppressedStats.Contains(stats);
        }

        /// <summary>
        /// Runs from the UpdatePerDay prefix, before the body reads the drain part.
        /// </summary>
        internal static void Begin(GeoHaven haven)
        {
            if (haven == null || Entries.ContainsKey(haven))
            {
                return;
            }

            GeoSite site = haven.Site;
            if (site == null || site.State != GeoSiteState.Functioning || haven.IsInfested)
            {
                return;
            }

            HavenZonesStats stats = haven.ZonesStats;
            GeoRangeComponent range = haven.Range;
            if (stats == null || range == null || range.Actor == null)
            {
                return;
            }

            float drainPart = stats.PopulationDrainPart;
            if (drainPart <= 0f)
            {
                ReportSuppressedElsewhere(haven);
                return;
            }

            ImmigrationMultipliers multipliers = MissionaryCenterMod.CurrentMultipliers();
            bool targetHasSurplus = HavenFood.HasFoodSurplus(haven);

            // Nothing to do when every factor that applies here is 1: the base game already
            // computes that amount, and leaving it alone is safer than re-implementing it.
            if (multipliers.FoodDeficitSource == 1f
                && multipliers.Global == 1f
                && (targetHasSurplus || multipliers.NoFoodSurplus == 1f))
            {
                return;
            }

            int total;
            bool anyCandidate;
            List<Pair> pairs = BuildPairs(haven, drainPart, multipliers, targetHasSurplus, out total, out anyCandidate);
            if (!anyCandidate)
            {
                return;
            }

            // The entry is stored before anything is suppressed, so a failure below cannot
            // leave the haven suppressed with no plan to settle it.
            Entries[haven] = new Entry
            {
                Stats = stats,
                SavedDrainPart = drainPart,
                Total = total,
                Pairs = pairs
            };

            SuppressedStats.Add(stats);
            Suppress(stats);
        }

        /// <summary>
        /// Runs from the UpdatePerDay postfix, and again from the finalizer so a throw after the
        /// population change still moves the sources. Only the first call finds an entry.
        /// </summary>
        internal static void Settle(GeoHaven haven)
        {
            if (haven == null)
            {
                return;
            }

            Entry entry;
            if (!Entries.TryGetValue(haven, out entry))
            {
                return;
            }

            Entries.Remove(haven);
            Restore(entry);

            if (!entry.GainReported)
            {
                // The body never reached the population change, so nobody arrived and nobody
                // leaves. This is the path taken when another mod's prefix skips the body.
                return;
            }

            for (int i = 0; i < entry.Pairs.Count; i++)
            {
                Pair pair = entry.Pairs[i];
                GeoHaven source = pair.Source;
                if (source == null || pair.Amount <= 0)
                {
                    continue;
                }

                GeoSite sourceSite = source.Site;
                if (sourceSite == null || sourceSite.State != GeoSiteState.Functioning)
                {
                    // The source is gone by the time the tick settles. Its people stay with it
                    // rather than being removed from a site that no longer exists.
                    continue;
                }

                int current = source.Population;
                int remaining = current - pair.Amount;
                if (remaining < 0)
                {
                    remaining = 0;
                }

                if (remaining != current)
                {
                    source.Population = remaining;
                }
            }
        }

        /// <summary>
        /// Drops the entry and the suppression without moving anyone. Used when the prefix
        /// fails before a plan was stored.
        /// </summary>
        internal static void Abort(GeoHaven haven)
        {
            if (haven == null)
            {
                return;
            }

            Entry entry;
            if (!Entries.TryGetValue(haven, out entry))
            {
                return;
            }

            Entries.Remove(haven);
            Restore(entry);
        }

        /// <summary>
        /// Returns the stored total and records that the game is about to add it, which is what
        /// lets the postfix charge the sources. Only reachable from the GetPopulationChange
        /// replacement, inside a tick this mod owns.
        /// </summary>
        internal static bool TryGetTickTotal(GeoHaven haven, out int total)
        {
            total = 0;

            Entry entry;
            if (haven == null || !Entries.TryGetValue(haven, out entry))
            {
                return false;
            }

            entry.GainReported = true;
            total = entry.Total;
            return true;
        }

        /// <summary>
        /// True when the reported population change for this haven should be left to the base
        /// game. That happens when another mod owns this tick: it has set PopulationDrainPart
        /// to 0 for a haven whose zones still drain, and it will report the amount itself.
        /// Outside a tick the answer is false.
        /// </summary>
        internal static bool ShouldDeferToBaseGame(GeoHaven haven)
        {
            if (haven == null)
            {
                return true;
            }

            HavenZonesStats stats = haven.ZonesStats;
            if (stats == null)
            {
                return true;
            }

            if (stats.PopulationDrainPart > 0f)
            {
                return false;
            }

            return ZonesCarryDrain(haven);
        }

        /// <summary>
        /// The immigration total projected from the haven's current state, for the haven details
        /// panel, the population tooltip and other callers outside the daily tick. May throw;
        /// the caller falls back to the base game value.
        /// </summary>
        internal static int ProjectImmigration(GeoHaven haven)
        {
            HavenZonesStats stats = haven.ZonesStats;
            GeoRangeComponent range = haven.Range;
            if (stats == null || range == null || range.Actor == null)
            {
                return 0;
            }

            float drainPart = stats.PopulationDrainPart;
            if (drainPart <= 0f)
            {
                return 0;
            }

            ImmigrationMultipliers multipliers = MissionaryCenterMod.CurrentMultipliers();
            bool targetHasSurplus = HavenFood.HasFoodSurplus(haven);

            int total;
            bool anyCandidate;
            BuildPairs(haven, drainPart, multipliers, targetHasSurplus, out total, out anyCandidate);
            return total;
        }

        private static void Suppress(HavenZonesStats stats)
        {
            Action<HavenZonesStats, float> setter = SetDrainPart;
            if (setter == null)
            {
                return;
            }

            try
            {
                setter(stats, 0f);
            }
            catch (Exception ex)
            {
                ReportSetterFailure(ex);
            }
        }

        private static void Restore(Entry entry)
        {
            if (entry.Stats == null)
            {
                return;
            }

            SuppressedStats.Remove(entry.Stats);

            Action<HavenZonesStats, float> setter = SetDrainPart;
            if (setter == null)
            {
                return;
            }

            try
            {
                // The game recalculates the property from the zones when the haven's population
                // changes, which happens inside the body. A recomputed value is more recent than
                // the one saved at the start of the tick, so it is left alone.
                if (entry.Stats.PopulationDrainPart != 0f)
                {
                    return;
                }

                setter(entry.Stats, entry.SavedDrainPart);
            }
            catch (Exception ex)
            {
                ReportSetterFailure(ex);
            }
        }

        private static void ReportSetterFailure(Exception ex)
        {
            if (_setterFailureReported)
            {
                return;
            }

            _setterFailureReported = true;
            Log.Error("Could not write PopulationDrainPart through its private setter; only the getter patch suppresses the base drain.", ex);
        }

        private static List<Pair> BuildPairs(
            GeoHaven haven,
            float drainPart,
            ImmigrationMultipliers multipliers,
            bool targetHasSurplus,
            out int total,
            out bool anyCandidate)
        {
            total = 0;
            anyCandidate = false;
            List<Pair> pairs = new List<Pair>();

            foreach (GeoSite candidate in haven.Range.SitesInRange)
            {
                if (candidate == null
                    || candidate.Type != GeoSiteType.Haven
                    || candidate.State != GeoSiteState.Functioning)
                {
                    continue;
                }

                GeoHaven source = candidate.GetComponent<GeoHaven>();
                if (source == null || source == haven)
                {
                    continue;
                }

                anyCandidate = true;

                float factor = ImmigrationMath.Combine(
                    HavenFood.HasFoodDeficit(source),
                    targetHasSurplus,
                    multipliers);

                int vanillaAmount = BaseDrainRate.Amount(haven, source, drainPart);
                int amount = ImmigrationMath.AdjustedAmount(vanillaAmount, factor, source.Population);
                if (amount <= 0)
                {
                    continue;
                }

                pairs.Add(new Pair { Source = source, Amount = amount });
                total += amount;
            }

            return pairs;
        }

        /// <summary>
        /// A haven whose zones carry DrainPopulationPart but whose stats report 0 has had the
        /// property zeroed by another mod in this tick, or its stats are stale. This mod has to
        /// run its prefix first to own the tick, so it reports that once and leaves the haven to
        /// the other mod rather than draining alongside it.
        /// </summary>
        private static void ReportSuppressedElsewhere(GeoHaven haven)
        {
            if (_suppressedElsewhereReported || !ZonesCarryDrain(haven))
            {
                return;
            }

            _suppressedElsewhereReported = true;
            Log.Info("PopulationDrainPart reads 0 on a haven whose zones still drain population. Another mod may have zeroed it, and this haven's daily update is left to that mod.");
        }

        private static bool ZonesCarryDrain(GeoHaven haven)
        {
            try
            {
                foreach (GeoHavenZone zone in haven.Zones)
                {
                    if (zone != null && zone.IsOperational && zone.Def != null && zone.Def.DrainPopulationPart > 0f)
                    {
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                // A half-built haven is not worth a second log line.
            }

            return false;
        }

        private static Action<HavenZonesStats, float> CreateDrainPartSetter()
        {
            try
            {
                MethodInfo setter = AccessTools.PropertySetter(typeof(HavenZonesStats), "PopulationDrainPart");
                if (setter == null)
                {
                    Log.Error("HavenZonesStats.PopulationDrainPart has no accessible setter; the base drain is suppressed through the getter patch only.");
                    return null;
                }

                return delegate(HavenZonesStats stats, float value)
                {
                    setter.Invoke(stats, new object[] { value });
                };
            }
            catch (Exception ex)
            {
                Log.Error("Could not build the PopulationDrainPart setter; the base drain is suppressed through the getter patch only.", ex);
                return null;
            }
        }
    }
}
