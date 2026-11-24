using System;
using HarmonyLib;
using PhoenixPoint.Tactical.Levels.Mist;

namespace MistRepellerFix
{
    /// <summary>
    /// Records every mist voxel the game spawns. The watcher turns the frame's spawns into
    /// one bounds and applies the repeller to any carrier whose effect radius overlaps it.
    /// This covers mist weapons, mist explosions, hurt reactions, TFTV's Fire to Empty to
    /// Mist conversion and other direct SetVoxelType(Mist) calls without a per-voxel actor
    /// or ability scan.
    ///
    /// The record is a finalizer, not a postfix. TFTV also patches VoxelSpawned with a
    /// prefix and a postfix, and its postfix rethrows. Harmony runs finalizers even when
    /// another patch throws or the original is skipped, so the spawn is still recorded
    /// regardless of patch order.
    /// </summary>
    [HarmonyPatch(typeof(TacticalVoxelMatrix), "VoxelSpawned")]
    internal static class TacticalVoxelMatrixVoxelSpawnedPatch
    {
        private static void Finalizer(TacticalVoxel voxel)
        {
            try
            {
                if (voxel != null && voxel.GetVoxelType() == TacticalVoxelType.Mist)
                {
                    MistRemoval.RecordMistSpawn(voxel);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not record a mist voxel spawn.", ex);
            }
        }
    }
}
