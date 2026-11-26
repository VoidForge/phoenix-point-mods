using System;
using HarmonyLib;
using PhoenixPoint.Modding;

namespace MultiTeamMissions
{
    /// <summary>
    /// Entry point of the mod. Phoenix Point's built in mod loader looks for the
    /// exported ModMain subclass in this assembly and calls OnModEnabled once the
    /// player enables the mod.
    /// </summary>
    public sealed class MultiTeamMissionsMod : ModMain
    {
        // The mod installs a Harmony postfix; Harmony cannot remove it without a
        // restart, so the game must not pretend the mod can be unloaded in place.
        public override bool CanSafelyDisable
        {
            get { return false; }
        }

        public override void OnModEnabled()
        {
            Log.Logger = Logger;

            Harmony harmony = HarmonyInstance as Harmony;
            if (harmony == null)
            {
                Log.Error("Harmony instance is missing; the mod cannot patch the deployment screen.");
                return;
            }

            Patch(harmony, typeof(DeploymentRosterPatch));
            Patch(harmony, typeof(DeploymentNoticePatch));
            Patch(harmony, typeof(RosterRowClickPatch));
            Patch(harmony, typeof(CaptureCapacityPatch.LaunchInstallHook));
            CaptureCapacityPatch.Initialize(harmony);
            TacticalModuleMergePatch.Initialize(harmony);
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

    internal static class Log
    {
        internal static ModLogger Logger;

        internal static void Info(string message)
        {
            try
            {
                if (Logger != null) Logger.LogInfo(message);
            }
            catch
            {
                // Logging must never break the deployment screen.
            }
        }

        internal static void Error(string message, Exception ex = null)
        {
            try
            {
                if (Logger != null) Logger.LogError(message, ex);
            }
            catch
            {
                // Logging must never break the deployment screen.
            }
        }
    }
}