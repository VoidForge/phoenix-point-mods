using System;
using HarmonyLib;
using Base.Defs;
using Base.Levels;
using PhoenixPoint.Modding;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// Makes immigration into a haven with a missionary center depend on food.
    ///
    /// 1. A missionary haven without a food surplus barely attracts anyone (0 by default).
    /// 2. A source haven that is in food deficit sends more people (twice as many by default).
    /// 3. Every immigration amount is scaled by one overall multiplier (1 by default).
    ///
    /// All three are float fields on the config, so the game's mod settings panel shows them
    /// as decimal input boxes. Setting them all to 1 reproduces the unmodified game.
    /// </summary>
    public sealed class MissionaryCenterMod : ModMain
    {
        private static MissionaryCenterConfig _config;

        // The mod leaves Harmony patches installed for the session, so the game must not
        // unload it in place.
        public override bool CanSafelyDisable
        {
            get { return false; }
        }

        internal static ImmigrationMultipliers CurrentMultipliers()
        {
            MissionaryCenterConfig config = _config;
            if (config == null)
            {
                // No config object means the panel cannot show or change anything. Keep the
                // shipped defaults rather than silently turning the mod off.
                return ImmigrationMath.Sanitize(0f, 2f, 1f);
            }

            return ImmigrationMath.Sanitize(
                config.NoFoodSurplusMultiplier,
                config.FoodDeficitSourceMultiplier,
                config.GlobalMultiplier);
        }

        public override void OnModEnabled()
        {
            Log.Logger = Logger;
            _config = Config as MissionaryCenterConfig;
            if (_config == null)
            {
                Log.Error("The mod has no config object; the settings panel will show nothing and the shipped defaults are used.");
            }

            ReportSettings("loaded");
            BaseDrainRate.Resolve();
            InstallPatches();
        }

        public override void ApplyDefRepoPatches(DefRepository defRepo)
        {
            // Runs on every level setup, which is after all mods have been enabled. This is
            // where a TFTV assembly that loaded after this mod is found.
            BaseDrainRate.Resolve();
        }

        public override void OnLevelStart(Level level)
        {
            BaseDrainRate.Resolve();
        }

        /// <summary>
        /// The panel calls this on every keystroke, so it writes the clamped values back into the
        /// config and logs only when a value had to be changed. Nothing else is needed: the
        /// multipliers are read from the config on every use.
        /// </summary>
        public override void OnConfigChanged()
        {
            MissionaryCenterConfig config = _config;
            if (config == null)
            {
                return;
            }

            float rawNoSurplus = config.NoFoodSurplusMultiplier;
            float rawDeficitSource = config.FoodDeficitSourceMultiplier;
            float rawGlobal = config.GlobalMultiplier;

            ImmigrationMultipliers clamped = ImmigrationMath.Sanitize(rawNoSurplus, rawDeficitSource, rawGlobal);
            if (clamped.NoFoodSurplus == rawNoSurplus
                && clamped.FoodDeficitSource == rawDeficitSource
                && clamped.Global == rawGlobal)
            {
                return;
            }

            config.NoFoodSurplusMultiplier = clamped.NoFoodSurplus;
            config.FoodDeficitSourceMultiplier = clamped.FoodDeficitSource;
            config.GlobalMultiplier = clamped.Global;

            Log.Info(string.Format(
                "Settings outside 0..{0} were clamped: no surplus {1}, source in deficit {2}, overall {3}.",
                ImmigrationMath.MaxMultiplier,
                clamped.NoFoodSurplus,
                clamped.FoodDeficitSource,
                clamped.Global));
        }

        private static void ReportSettings(string reason)
        {
            ImmigrationMultipliers multipliers = CurrentMultipliers();
            Log.Info(string.Format(
                "Settings {0}: no surplus {1}, source in deficit {2}, overall {3}.",
                reason,
                multipliers.NoFoodSurplus,
                multipliers.FoodDeficitSource,
                multipliers.Global));
        }

        private void InstallPatches()
        {
            Harmony harmony = HarmonyInstance as Harmony;
            if (harmony == null)
            {
                Log.Error("Harmony instance is missing; the missionary center behaviour is unchanged.");
                return;
            }

            Patch(harmony, typeof(UpdatePerDayPatch));
            Patch(harmony, typeof(GetPopulationChangePatch));
            Patch(harmony, typeof(DrainPartSuppressionPatch));
        }

        private static void Patch(Harmony harmony, Type patchType)
        {
            try
            {
                harmony.CreateClassProcessor(patchType).Patch();
                Log.Info("Applied patch " + patchType.Name + ".");
            }
            catch (Exception ex)
            {
                Log.Error("Could not apply patch " + patchType.FullName + ".", ex);
            }
        }
    }
}
