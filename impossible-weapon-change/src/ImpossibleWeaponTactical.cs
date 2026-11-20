using PhoenixPoint.Modding;

namespace ImpossibleWeaponChange
{
    public sealed class ImpossibleWeaponTactical : ModTactical
    {
        public override void OnTacticalStart()
        {
            ImpossibleWeaponChangeMod mod = Main as ImpossibleWeaponChangeMod;
            if (mod != null)
            {
                mod.ScheduleDeferredApply();
            }
        }

        public override void OnNewTurn(int turnNumber)
        {
            // TFTV can defer its own OnTacticalStart until the deployment phase
            // is confirmed. Reapplying at the start of a turn catches that path
            // and any other late write to the same weapon fields.
            ImpossibleWeaponChangeMod mod = Main as ImpossibleWeaponChangeMod;
            if (mod != null)
            {
                mod.ApplyDeferredNow();
            }
        }
    }
}
