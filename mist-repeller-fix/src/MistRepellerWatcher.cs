using System;
using UnityEngine;

namespace MistRepellerFix
{
    /// <summary>
    /// Runs after the frame's voxel spawns and applies the repeller once per carrier whose
    /// effect radius overlaps the mist spawned in that frame. Attached to the mod object,
    /// so it lives as long as the mod.
    /// </summary>
    public sealed class MistRepellerWatcher : MonoBehaviour
    {
        private void LateUpdate()
        {
            try
            {
                MistRemoval.SweepSpawnsIfPending();
            }
            catch (Exception ex)
            {
                Log.Error("Immediate mist sweep failed.", ex);
            }
        }
    }
}
