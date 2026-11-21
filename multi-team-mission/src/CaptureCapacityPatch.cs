using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PhoenixPoint.Geoscape.Entities;
using PhoenixPoint.Geoscape.Entities.Interception.Equipments;

namespace MultiTeamMissions
{
    /// <summary>
    /// Makes TFTV's limited capture capacity the sum of every aircraft at the
    /// mission site instead of the capacity of one aircraft.
    ///
    /// TFTV computes the capacity in TFTVCapturePandorans.CheckCaptureCapability
    /// (TFTV.dll, internal class). Under the Aircraft Rework it asks
    /// GetSquadGeoVehicle for a single aircraft: the vehicle that carries the last
    /// soldier of the squad. It then adds that aircraft's slot count (the
    /// VehicleDef lookup below) plus 8 when that same aircraft carries the Scylla
    /// capture module. With a squad drawn from several aircraft, every other
    /// aircraft contributes nothing, and the value taken from the one aircraft is
    /// not even necessarily the largest one on the site.
    ///
    /// The patch is installed at run time on that method, so the mod still loads
    /// without TFTV and does not reference TFTV.dll. Because TFTV is a separate
    /// assembly that may be loaded after this one, installation is retried on
    /// every mission launch until it succeeds.
    ///
    /// The postfix only rewrites the capacity when TFTV ended up with a limited
    /// capacity (0 or more). A negative value is TFTV's own signal that no
    /// aircraft limit applies (containment facility in a base defence, capture
    /// research missing, capture option off, or no containment space), and the
    /// postfix leaves it alone.
    /// </summary>
    internal static class CaptureCapacityPatch
    {
        private const string CapturePandoransTypeName = "TFTV.TFTVCapturePandorans";
        private const string CheckMethodName = "CheckCaptureCapability";
        private const string CapacityFieldName = "AircraftCaptureCapacity";
        private const string ScyllaModuleFieldName = "ScyllaCaptureModulePresent";

        // TFTV adds this much to the aircraft that carries the Scylla capture
        // module. The module is a GeoVehicleModuleDef whose bonus type is
        // SurvivalOdds.
        private const int ScyllaCaptureModuleSlots = 8;

        private static Harmony _harmony;
        private static FieldInfo _capacityField;
        private static FieldInfo _scyllaModuleField;
        private static bool _reportedMissingTftv;
        private static bool _reportedInstallProblem;

        internal static void Initialize(Harmony harmony)
        {
            _harmony = harmony;
            TryInstall();
        }

        /// <summary>
        /// Resolves TFTV's type and members and applies the postfix. Safe to call
        /// repeatedly; it returns immediately once the patch is in place.
        /// </summary>
        internal static void TryInstall()
        {
            if (_capacityField != null || _harmony == null)
            {
                return;
            }

            try
            {
                Type captureType = FindType(CapturePandoransTypeName);
                if (captureType == null)
                {
                    if (!_reportedMissingTftv)
                    {
                        _reportedMissingTftv = true;
                        Log.Info("TFTV is not loaded; capture capacity is left to TFTV. The patch is retried on every mission launch.");
                    }

                    return;
                }

                MethodInfo check = captureType.GetMethod(
                    CheckMethodName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(GeoMission) },
                    null);

                FieldInfo capacity = captureType.GetField(
                    CapacityFieldName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                FieldInfo scyllaModule = captureType.GetField(
                    ScyllaModuleFieldName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                if (check == null || check.ReturnType != typeof(void))
                {
                    ReportInstallProblem("TFTV.TFTVCapturePandorans.CheckCaptureCapability(GeoMission) was not found; capture capacity stays with TFTV.");
                    return;
                }

                if (capacity == null || capacity.FieldType != typeof(int))
                {
                    ReportInstallProblem("TFTV.TFTVCapturePandorans.AircraftCaptureCapacity was not found as an int field; capture capacity stays with TFTV.");
                    return;
                }

                if (scyllaModule == null || scyllaModule.FieldType != typeof(bool))
                {
                    ReportInstallProblem("TFTV.TFTVCapturePandorans.ScyllaCaptureModulePresent was not found as a bool field; capture capacity stays with TFTV.");
                    return;
                }

                MethodInfo postfix = typeof(CaptureCapacityPatch).GetMethod(
                    "Postfix",
                    BindingFlags.NonPublic | BindingFlags.Static);

                _harmony.Patch(check, postfix: new HarmonyMethod(postfix));

                _capacityField = capacity;
                _scyllaModuleField = scyllaModule;
                Log.Info("Capture capacity now sums every aircraft at the mission site (patched TFTV.TFTVCapturePandorans.CheckCaptureCapability).");
            }
            catch (Exception ex)
            {
                ReportInstallProblem("Could not patch TFTV's capture capacity calculation.", ex);
            }
        }

        /// <summary>
        /// Reports an install problem once. The install is retried on every mission
        /// launch and every deployment screen, so an unconditional log would repeat
        /// the same line many times per session.
        /// </summary>
        private static void ReportInstallProblem(string message, Exception ex = null)
        {
            if (_reportedInstallProblem)
            {
                return;
            }

            _reportedInstallProblem = true;
            if (ex == null)
            {
                Log.Error(message);
            }
            else
            {
                Log.Error(message, ex);
            }
        }

        private static Type FindType(string fullName)
        {
            Type type = Type.GetType(fullName + ", TFTV", false);
            if (type != null)
            {
                return type;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = assembly.GetType(fullName, false);
                }
                catch
                {
                    continue;
                }

                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        /// <summary>
        /// Runs after TFTV has set AircraftCaptureCapacity. __args is used instead
        /// of a parameter named after TFTV's own parameter, so a rename inside TFTV
        /// cannot silently hand this postfix a null mission.
        /// </summary>
        private static void Postfix(object[] __args)
        {
            try
            {
                if (_capacityField == null || _scyllaModuleField == null)
                {
                    return;
                }

                GeoMission mission = __args != null && __args.Length > 0 ? __args[0] as GeoMission : null;
                if (mission == null || mission.Site == null)
                {
                    return;
                }

                int singleAircraftCapacity = (int)_capacityField.GetValue(null);
                if (singleAircraftCapacity < 0)
                {
                    // TFTV decided that no aircraft limit applies; keep its result.
                    return;
                }

                List<GeoVehicle> aircraft = new List<GeoVehicle>();
                IEnumerable<GeoVehicle> onSite = mission.Site.GetPlayerVehiclesOnSite();
                if (onSite != null)
                {
                    foreach (GeoVehicle vehicle in onSite)
                    {
                        if (vehicle != null)
                        {
                            aircraft.Add(vehicle);
                        }
                    }
                }

                List<string> defNames = new List<string>(aircraft.Count);
                List<bool> carriesModule = new List<bool>(aircraft.Count);
                foreach (GeoVehicle vehicle in aircraft)
                {
                    defNames.Add(VehicleDefName(vehicle));
                    carriesModule.Add(HasScyllaCaptureModule(vehicle));
                }

                bool scyllaCaptureModule;
                int total = SumCaptureSlots(defNames, carriesModule, out scyllaCaptureModule);

                _capacityField.SetValue(null, total);
                if (scyllaCaptureModule && !(bool)_scyllaModuleField.GetValue(null))
                {
                    // Any aircraft at the site carries the module, so a Scylla
                    // needs half the slots TFTV charges without it.
                    _scyllaModuleField.SetValue(null, true);
                }

                Log.Info(string.Format(
                    "Capture capacity for mission {0}: {1} aircraft at {2} give {3} slots; TFTV's single aircraft gave {4}.",
                    mission.MissionDef != null ? mission.MissionDef.name : "?",
                    aircraft.Count,
                    mission.Site.Name,
                    total,
                    singleAircraftCapacity));
            }
            catch (Exception ex)
            {
                Log.Error("Could not sum the capture capacity of the aircraft at the mission site.", ex);
            }
        }

        private static string VehicleDefName(GeoVehicle vehicle)
        {
            GeoVehicleDef def = vehicle.VehicleDef;
            return def != null ? def.name : null;
        }

        /// <summary>
        /// The slots one aircraft contributes: the slot count TFTV assigns to its
        /// def, plus the Scylla capture module bonus when that aircraft carries the
        /// module.
        /// </summary>
        internal static int CaptureSlotsForAircraft(string vehicleDefName, bool carriesScyllaCaptureModule)
        {
            int slots = CaptureSlotsForVehicleDefName(vehicleDefName);
            if (carriesScyllaCaptureModule)
            {
                slots += ScyllaCaptureModuleSlots;
            }

            return slots;
        }

        /// <summary>
        /// Sums what each aircraft contributes. The vehicle walk stays in the
        /// postfix; this arithmetic is separate so a headless test can drive it.
        /// </summary>
        internal static int SumCaptureSlots(
            IList<string> vehicleDefNames,
            IList<bool> carriesScyllaCaptureModule,
            out bool anyScyllaCaptureModule)
        {
            anyScyllaCaptureModule = false;
            if (vehicleDefNames == null)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < vehicleDefNames.Count; i++)
            {
                bool carriesModule = carriesScyllaCaptureModule != null
                    && i < carriesScyllaCaptureModule.Count
                    && carriesScyllaCaptureModule[i];

                anyScyllaCaptureModule |= carriesModule;
                total += CaptureSlotsForAircraft(vehicleDefNames[i], carriesModule);
            }

            return total;
        }

        /// <summary>
        /// The slot count TFTV assigns to one aircraft, matched by def name the same
        /// way TFTV looks these defs up by name. A def TFTV does not list carries
        /// no capture slots, which is what TFTV itself does with such an aircraft.
        /// </summary>
        internal static int CaptureSlotsForVehicleDefName(string vehicleDefName)
        {
            switch (vehicleDefName)
            {
                case "ANU_Blimp_Def":
                case "ANU_Blimp_Def_12_Slots":
                case "PP_MaskedManticore_Def":
                case "PP_ManticoreMasked_Def_8_Slots":
                    return 8;
                case "NJ_Thunderbird_Def":
                case "NJ_Thunderbird_Def_7_Slots":
                    return 7;
                case "PP_Manticore_Def":
                case "PP_Manticore_Def_6_Slots":
                    return 6;
                case "SYN_Helios_Def":
                case "SYN_Helios_Def_5_Slots":
                    return 5;
                default:
                    return 0;
            }
        }

        private static bool HasScyllaCaptureModule(GeoVehicle vehicle)
        {
            IEnumerable<GeoVehicleEquipment> modules = vehicle.Modules;
            if (modules == null)
            {
                return false;
            }

            foreach (GeoVehicleEquipment module in modules)
            {
                if (module != null
                    && module.ModuleDef != null
                    && module.ModuleDef.BonusType == GeoVehicleModuleDef.GeoVehicleModuleBonusType.SurvivalOdds)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gives the patch a second chance to install when TFTV's assembly was not
        /// loaded yet. A mission launch is the last safe moment: ModifyMissionData,
        /// where TFTV calls CheckCaptureCapability, runs inside this method.
        /// </summary>
        [HarmonyPatch(typeof(GeoMission), "Launch")]
        internal static class LaunchInstallHook
        {
            private static void Prefix()
            {
                TryInstall();
            }
        }
    }
}
