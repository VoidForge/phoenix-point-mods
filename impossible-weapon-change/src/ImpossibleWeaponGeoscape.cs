using PhoenixPoint.Modding;

namespace ImpossibleWeaponChange
{
    public sealed class ImpossibleWeaponGeoscape : ModGeoscape
    {
        public override void OnGeoscapeStart()
        {
            ImpossibleWeaponChangeMod mod = Main as ImpossibleWeaponChangeMod;
            if (mod != null)
            {
                mod.ScheduleDeferredApply();
            }
        }
    }
}
