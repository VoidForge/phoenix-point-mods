using System;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// The three configurable multipliers, already clamped to a usable range.
    /// </summary>
    internal struct ImmigrationMultipliers
    {
        // Applied when the missionary haven has no food surplus.
        internal float NoFoodSurplus;

        // Applied when the haven the migrants come from is in food deficit.
        internal float FoodDeficitSource;

        // Applied to every immigration amount.
        internal float Global;

        internal static ImmigrationMultipliers Neutral
        {
            get { return new ImmigrationMultipliers { NoFoodSurplus = 1f, FoodDeficitSource = 1f, Global = 1f }; }
        }
    }

    /// <summary>
    /// The whole immigration formula, with no game types in it so the behaviour can be
    /// tested headless:
    ///
    ///   amount = round(vanilla amount * global * (source in deficit ? deficit : 1)
    ///                                        * (missionary haven has surplus ? 1 : no surplus))
    ///
    /// "Food deficit" is the boundary the game itself uses for starvation:
    /// GeoHaven.GetDyingPopulation treats a haven as starving when its food output is
    /// below its population, so surplus means food output at or above population.
    /// </summary>
    internal static class ImmigrationMath
    {
        // Stops a mistyped value in the settings panel from producing absurd amounts.
        internal const float MaxMultiplier = 100f;

        /// <summary>
        /// Rounds half to even, which is what Mathf.RoundToInt does in the game.
        /// </summary>
        internal static int RoundToInt(float value)
        {
            return (int)Math.Round((double)value, MidpointRounding.ToEven);
        }

        internal static bool HasFoodDeficit(int food, int population)
        {
            return food < population;
        }

        internal static float Combine(bool sourceHasDeficit, bool targetHasSurplus, ImmigrationMultipliers multipliers)
        {
            float factor = multipliers.Global;
            if (sourceHasDeficit)
            {
                factor *= multipliers.FoodDeficitSource;
            }
            if (!targetHasSurplus)
            {
                factor *= multipliers.NoFoodSurplus;
            }
            return factor;
        }

        /// <summary>
        /// Scales one vanilla immigration amount and keeps it inside the number of people
        /// the source haven actually has. A factor below 1 gives people back, so the
        /// result can be smaller than the vanilla amount but never negative.
        /// </summary>
        internal static int AdjustedAmount(int vanillaAmount, float factor, int availablePopulation)
        {
            if (vanillaAmount <= 0)
            {
                return 0;
            }

            if (availablePopulation < 0)
            {
                availablePopulation = 0;
            }

            double scaled = vanillaAmount * (double)factor;
            if (double.IsNaN(scaled) || scaled <= 0d)
            {
                return 0;
            }

            if (scaled > (double)availablePopulation)
            {
                return availablePopulation;
            }

            return (int)Math.Round(scaled, MidpointRounding.ToEven);
        }

        /// <summary>
        /// Clamps one settings field into 0..MaxMultiplier. Negative and NaN values
        /// become 0, which is the "no immigration" end of the scale.
        /// </summary>
        internal static float SanitizeOne(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
            {
                return 0f;
            }

            if (value > MaxMultiplier)
            {
                return MaxMultiplier;
            }

            return value;
        }

        internal static ImmigrationMultipliers Sanitize(float noFoodSurplus, float foodDeficitSource, float global)
        {
            return new ImmigrationMultipliers
            {
                NoFoodSurplus = SanitizeOne(noFoodSurplus),
                FoodDeficitSource = SanitizeOne(foodDeficitSource),
                Global = SanitizeOne(global)
            };
        }
    }
}
