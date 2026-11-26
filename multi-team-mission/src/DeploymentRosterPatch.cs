using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PhoenixPoint.Geoscape.Entities;
using PhoenixPoint.Geoscape.Levels;
using PhoenixPoint.Geoscape.View.ViewStates;

namespace MultiTeamMissions
{
    /// <summary>
    /// Rebuilds the deployment roster from every aircraft parked at the mission site.
    ///
    /// Vanilla builds that roster in UIStateRosterDeployment's constructor from
    /// GeoMission.GetDeploymentSources, which returns the aircraft the mission was
    /// started from plus every other faction vehicle at the site, plus the site
    /// itself when the faction owns it.
    ///
    /// TFTV's Aircraft Rework (TFTV.dll, AircraftReworkMissionDeployment.
    /// GeoMission_GetDeploymentSource_Patch) adds a postfix to that method which
    /// replaces the list with the single starting aircraft, so the deployment
    /// screen only ever offers one aircraft's soldiers.
    ///
    /// This postfix runs on the constructor instead of on GetDeploymentSources, so
    /// it does not fight TFTV for patch order: the constructor has already
    /// finished by the time it runs, and EnterState reads the fields it writes.
    /// Nothing here limits how many soldiers can be deployed; the deployment
    /// screen's own limit handling is left alone.
    /// </summary>
    [HarmonyPatch(typeof(UIStateRosterDeployment), MethodType.Constructor, new Type[]
    {
        typeof(GeoMission),
        typeof(GeoFaction),
        typeof(IGeoCharacterContainer),
        typeof(bool)
    })]
    internal static class DeploymentRosterPatch
    {
        private static AccessTools.FieldRef<UIStateRosterDeployment, List<IGeoCharacterContainer>> _containers;
        private static AccessTools.FieldRef<UIStateRosterDeployment, List<GeoCharacter>> _selection;

        private static bool EnsureFields()
        {
            if (_containers != null && _selection != null)
            {
                return true;
            }

            try
            {
                // FieldRefAccess throws when the field is missing, so the failure is
                // reported here with a message that names the cause.
                _containers = AccessTools.FieldRefAccess<UIStateRosterDeployment, List<IGeoCharacterContainer>>("_characterContainers");
                _selection = AccessTools.FieldRefAccess<UIStateRosterDeployment, List<GeoCharacter>>("_selectedDeployment");
            }
            catch (Exception ex)
            {
                Log.Error("Could not bind UIStateRosterDeployment._characterContainers / _selectedDeployment; this game build does not match the mod.", ex);
                return false;
            }

            return true;
        }

        private static void Postfix(UIStateRosterDeployment __instance, GeoMission mission, GeoFaction forFaction, IGeoCharacterContainer initialContainer)
        {
            try
            {
                if (__instance == null || mission == null)
                {
                    return;
                }

                // The deployment screen opens before GeoMission.Launch. Installing
                // the capture capacity patch here as well means it is in place for
                // the first mission even when TFTV was loaded after this mod. It runs
                // before the field binding below, so a game build that breaks that
                // binding does not also cost this retry.
                CaptureCapacityPatch.TryInstall();
                TacticalModuleMergePatch.TryInstall();

                if (!EnsureFields())
                {
                    return;
                }

                List<IGeoCharacterContainer> sources = BuildDeploymentSources(mission, forFaction, initialContainer);
                if (sources.Count <= 1)
                {
                    // Single aircraft, nothing to merge. Leave the vanilla result alone.
                    return;
                }

                // Build the selection before writing either field, so a failure here
                // leaves the screen exactly as the game built it.
                List<GeoCharacter> selection = mission
                    .GetDefaultDeploymentSetup(sources.SelectMany(source => source.GetAllCharacters()))
                    .ToList();

                _containers(__instance) = sources;
                _selection(__instance) = selection;

                try
                {
                    Log.Info(string.Format(
                        "Deployment roster built from {0} sources ({1} soldiers) for mission {2}.",
                        sources.Count,
                        sources.Sum(source => source == null ? 0 : source.GetCharacterCount()),
                        mission.MissionDef.name));
                }
                catch
                {
                    // Both fields are written; a logging failure is not a patch failure.
                }
            }
            catch (Exception ex)
            {
                Log.Error("Failed to build the multi-team deployment roster.", ex);
            }
        }

        /// <summary>
        /// The body of vanilla GeoMission.GetDeploymentSources. TFTV replaces the
        /// result of that method, so the same rule is applied here instead.
        /// </summary>
        private static List<IGeoCharacterContainer> BuildDeploymentSources(GeoMission mission, GeoFaction faction, IGeoCharacterContainer priorityContainer)
        {
            List<IGeoCharacterContainer> sources = new List<IGeoCharacterContainer>();

            if (mission.MissionDef.DeployOnlyFromActiveVehicle)
            {
                // Mission types that are meant to be flown by one aircraft only.
                if (priorityContainer != null)
                {
                    sources.Add(priorityContainer);
                }

                return sources;
            }

            if (priorityContainer != null)
            {
                sources.Add(priorityContainer);
            }

            foreach (GeoVehicle vehicle in mission.Site.Vehicles)
            {
                if (vehicle == null || vehicle.Owner != faction)
                {
                    continue;
                }

                if (ReferenceEquals(vehicle, priorityContainer))
                {
                    continue;
                }

                sources.Add(vehicle);
            }

            if (mission.Site.Owner == faction && !ReferenceEquals(mission.Site, priorityContainer))
            {
                sources.Add(mission.Site);
            }

            return sources;
        }
    }
}
