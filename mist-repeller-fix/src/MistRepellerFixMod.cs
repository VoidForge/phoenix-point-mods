using System;
using HarmonyLib;
using PhoenixPoint.Modding;

namespace MistRepellerFix
{
    /// <summary>
    /// The Synedrion Mist Repeller attachment gives the wearer a passive ApplyEffectAbility
    /// whose effect is a RemoveTacticalVoxelEffect with VoxelsToRemove set to Mist. The
    /// ability has ApplyOnMove set, so ApplyEffectAbility subscribes to
    /// TacticalLevel.ActorMovedInNewTileEvent in AbilityAdded and clears the mist around the
    /// actor each time it enters a new tile. It does not clear mist at the start of the
    /// actor's turn, so a soldier that stands still in mist keeps the mist, and
    /// TacticalActor.StartTurn still runs ApplyMistEffects on it.
    ///
    /// This mod adds the start-of-turn application. TacticalActor.StartTurn restarts the
    /// actor's abilities (which calls TacticalAbility.StartTurn on each of them) and then
    /// calls ApplyMistEffects. A prefix on TacticalActor.StartTurn runs before both, so the
    /// mist is gone before the will point reduction is calculated.
    ///
    /// The mod does not change defs. It finds mist-removal abilities by their effect type
    /// and voxel flag, so it also covers mod-created clones of the repeller (TFTV creates
    /// one for the Aspida) without naming any def or GUID.
    /// </summary>
    public sealed class MistRepellerFixMod : ModMain
    {
        // Harmony can unpatch, but the mod does not unpatch on disable, so the game must
        // not unload it in place.
        public override bool CanSafelyDisable => false;

        public override void OnModEnabled()
        {
            Log.Logger = Logger;

            Harmony harmony = HarmonyInstance as Harmony;
            if (harmony == null)
            {
                Log.Error("Harmony instance is missing; cannot patch TacticalActor.StartTurn.");
                return;
            }

            try
            {
                harmony.CreateClassProcessor(typeof(TacticalActorStartTurnPatch)).Patch();
                Log.Info("Patched TacticalActor.StartTurn for start-of-turn mist removal.");
            }
            catch (Exception ex)
            {
                Log.Error("Could not patch TacticalActor.StartTurn.", ex);
            }
        }
    }
}
