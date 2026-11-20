using PhoenixPoint.Modding;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// The three settings the mod exposes in the game's mod settings panel. Each one is
    /// a float field, which the panel renders as a decimal input box.
    ///
    /// Immigration from haven j into missionary haven i is
    ///
    ///   round(vanilla amount * Global
    ///         * (j in food deficit ? FoodDeficitSource : 1)
    ///         * (i has food surplus ? 1 : NoFoodSurplus))
    ///
    /// Setting all three to 1 restores the unmodified game.
    /// </summary>
    public class MissionaryCenterConfig : ModConfig
    {
        [ConfigField(
            "No food surplus",
            "Applied when the missionary haven itself has no food surplus, that is when its food output is below its population. 0 means its missionary center attracts nobody, 1 means no change.")]
        public float NoFoodSurplusMultiplier = 0f;

        [ConfigField(
            "Source in food deficit",
            "Applied when the haven the migrants come from has a food deficit, that is when its food output is below its population. 1 means no change, 2 means twice as many people move.")]
        public float FoodDeficitSourceMultiplier = 2f;

        [ConfigField(
            "Overall immigration",
            "Applied to every immigration amount whatever the food situation. 1 means no change.")]
        public float GlobalMultiplier = 1f;
    }
}
