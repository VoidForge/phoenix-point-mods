using PhoenixPoint.Modding;

namespace ImpossibleWeaponChange
{
    /// <summary>
    /// The two mutually exclusive behaviours offered by the mod. Phoenix Point's
    /// mod settings screen renders a public enum field as an arrow picker, which
    /// gives the requested dropdown.
    /// </summary>
    public enum StatMode
    {
        Vanilla,
        Custom,
    }

    public sealed class ImpossibleWeaponConfig : ModConfig
    {
        [ConfigField(
            "Impossible weapon stats",
            "Vanilla always restores the original ancient-tech weapon stats after TFTV changes them. " +
            "Custom applies the values in ImpossibleWeapons.json in the mod folder. " +
            "The shipped JSON contains the vanilla values.")]
        public StatMode Mode = StatMode.Vanilla;
    }
}
