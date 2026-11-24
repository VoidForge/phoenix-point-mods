using System;
using HarmonyLib;
using PhoenixPoint.Modding;
using UnityEngine;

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
    /// This mod adds two things:
    ///
    /// 1. A prefix on TacticalActor.StartTurn, which runs before RestartAbilities and
    ///    before ApplyMistEffects, so the mist is gone before the will point reduction.
    /// 2. An immediate sweep, because mist can also be created after the turn starts, by a
    ///    mist weapon, explosion, hurt reaction or a script. A postfix on
    ///    TacticalVoxelMatrix.VoxelSpawned records the frame's mist spawns, and a LateUpdate
    ///    watcher applies the repeller to any carrier whose effect radius overlaps them.
    ///
    /// The mod does not change defs. It finds the repeller by the granting item or the
    /// MistRepeller ability/effect name, plus the effect type and the mist flag, so it
    /// covers the vanilla repeller and TFTV's Aspida clone without hardcoding a GUID.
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
                Log.Error("Harmony instance is missing; cannot patch mist removal.");
                return;
            }

            EnsureWatcher();

            Patch(harmony, typeof(TacticalActorStartTurnPatch));
            Patch(harmony, typeof(TacticalVoxelMatrixVoxelSpawnedPatch));
        }

        private void EnsureWatcher()
        {
            try
            {
                if (ModGO != null)
                {
                    if (ModGO.GetComponent<MistRepellerWatcher>() == null)
                    {
                        ModGO.AddComponent<MistRepellerWatcher>();
                        Log.Info("Added the immediate mist watcher to the mod object.");
                    }
                    return;
                }

                GameObject watcher = new GameObject("MistRepellerFixWatcher");
                UnityEngine.Object.DontDestroyOnLoad(watcher);
                watcher.AddComponent<MistRepellerWatcher>();
                Log.Info("Created a separate object for the immediate mist watcher.");
            }
            catch (Exception ex)
            {
                Log.Error("Could not add the immediate mist watcher.", ex);
            }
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
