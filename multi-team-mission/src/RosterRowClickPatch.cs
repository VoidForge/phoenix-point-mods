using System;
using HarmonyLib;
using PhoenixPoint.Geoscape.View.ViewControllers.Roster;

namespace MultiTeamMissions
{
    /// <summary>
    /// Re-enables the soldier rows of the second and later aircraft in the
    /// deployment screen.
    ///
    /// Vanilla's GeoRosterItem.UpdateColors sets RowButton.IsEnabled = false for
    /// every row whose container is not the roster's primary container, and
    /// PhoenixGeneralButton.OnPointerClick ignores clicks while IsEnabled is
    /// false. With a roster merged from several aircraft, soldiers from the
    /// other aircraft can still be ticked for the squad, but clicking their row
    /// does nothing: the soldier is not selected, so the squad bay and the
    /// soldier details stay on the first aircraft's soldiers.
    ///
    /// Rows are created from a prefab per roster filter, and the filter mode is
    /// stored on the row itself (GeoRosterItem.RowMode), so only rows of the
    /// deployment filter are re-enabled and every other roster (personnel, base,
    /// containment) keeps the game's behaviour.
    /// </summary>
    [HarmonyPatch(typeof(GeoRosterItem), "UpdateColors")]
    internal static class RosterRowClickPatch
    {
        private static void Postfix(GeoRosterItem __instance)
        {
            try
            {
                if (__instance == null || __instance.RowButton == null)
                {
                    return;
                }

                // Deployment rows come from the deployment filter's prefab. Check
                // both the row's filter mode and its deployment component, so a
                // prefab that differs from its filter still gets fixed.
                if (__instance.RowMode != GeoRosterFilterMode.Deployment
                    && __instance.GetComponent<GeoRosterDeploymentItem>() == null)
                {
                    return;
                }

                if (__instance.RowButton.IsEnabled)
                {
                    return;
                }

                __instance.RowButton.IsEnabled = true;

                // UpdateColors has already applied the disabled visuals, so apply
                // the enabled ones again. This also refreshes the colour elements.
                __instance.RowButton.ResetButtonAnimations();
            }
            catch (Exception ex)
            {
                Log.Error("Could not re-enable a deployment roster row.", ex);
            }
        }
    }
}