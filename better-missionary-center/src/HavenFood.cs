using System;
using PhoenixPoint.Geoscape.Entities;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// Reads whether a haven is starving, using the same two numbers the game uses in
    /// GeoHaven.GetDyingPopulation: GetTotalHavenOutput().Food against Population.
    ///
    /// A haven whose numbers cannot be read is reported as fed. That keeps the factor at
    /// 1 for that haven instead of inventing a shortage, so a broken read falls back to
    /// the unmodified rate rather than to a penalty.
    /// </summary>
    internal static class HavenFood
    {
        internal static bool HasFoodDeficit(GeoHaven haven)
        {
            int food;
            int population;
            if (!TryRead(haven, out food, out population))
            {
                return false;
            }

            return ImmigrationMath.HasFoodDeficit(food, population);
        }

        internal static bool HasFoodSurplus(GeoHaven haven)
        {
            return !HasFoodDeficit(haven);
        }

        private static bool TryRead(GeoHaven haven, out int food, out int population)
        {
            food = 0;
            population = 0;

            if (haven == null || haven.Site == null || haven.ZonesStats == null)
            {
                return false;
            }

            try
            {
                food = haven.ZonesStats.GetTotalHavenOutput().Food;
            }
            catch (Exception)
            {
                // GetTotalHavenOutput reads the owning faction's modifiers, which are not
                // always assigned yet while a level is being set up.
                return false;
            }

            population = haven.Population;
            return true;
        }
    }
}
