using System;
using Base.Core;
using Base.UI.MessageBox;
using HarmonyLib;
using PhoenixPoint.Geoscape.View.ViewStates;

namespace MultiTeamMissions
{
    /// <summary>
    /// Shows a one-time in-game warning when the module merge cannot be
    /// installed. A log line is easy to miss, and the warning states that
    /// module merging is off and that the mod or TFTV needs an update.
    /// </summary>
    internal static class ModNotice
    {
        private const string ModuleMismatchMessage =
            "Multi-Team Missions: TFTV's tactical module data could not be used, so tactical module merging is off. Update the mod or TFTV.";

        private static string _pending;
        private static bool _shown;

        internal static void QueueModuleMismatch()
        {
            Queue(ModuleMismatchMessage);
        }

        internal static void Queue(string message)
        {
            if (_shown || string.IsNullOrEmpty(message))
            {
                return;
            }

            _pending = message;
        }

        internal static void ClearPending()
        {
            _pending = null;
        }

        /// <summary>
        /// Called after the deployment screen has entered its state. The game's
        /// message box is available there. If the UI is not ready, the message
        /// stays queued for the next deployment screen.
        /// </summary>
        internal static void TryShow()
        {
            if (_shown || string.IsNullOrEmpty(_pending))
            {
                return;
            }

            try
            {
                MessageBox messageBox = GameUtl.GetMessageBox();
                if (messageBox == null)
                {
                    return;
                }

                messageBox.ShowSimplePrompt(
                    _pending,
                    MessageBoxIcon.Warning,
                    MessageBoxButtons.OK,
                    (MessageBox.MessageBoxCallback)null,
                    null);

                _shown = true;
                _pending = null;
            }
            catch (Exception ex)
            {
                Log.Error("Could not show the TFTV compatibility notice.", ex);
            }
        }
    }

    /// <summary>
    /// Waits until the deployment screen is visible, then shows the queued
    /// warning. The constructor patch runs before the screen enters its state,
    /// so this is the first safe point for a modal notice.
    /// </summary>
    [HarmonyPatch(typeof(UIStateRosterDeployment), "EnterState")]
    internal static class DeploymentNoticePatch
    {
        private static void Postfix()
        {
            ModNotice.TryShow();
        }
    }
}
