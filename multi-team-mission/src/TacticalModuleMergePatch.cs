using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PhoenixPoint.Geoscape.Entities;

namespace MultiTeamMissions
{
    /// <summary>
    /// Merges TFTV's tactical aircraft modules across every player aircraft at a
    /// mission site.
    ///
    /// TFTV's Aircraft Rework snapshots the tactical modules of one aircraft in
    /// AircraftReworkTacticalModules.CheckTacticallyRelevantModulesOnVehicle.
    /// The snapshot is a set of private static int fields, one per module
    /// effect. TFTV calls that method from its GeoMission.Launch postfix with
    /// GeoMission.GetLocalAircraft(squad), so only the aircraft with the most
    /// soldiers of the squad contributes modules.
    ///
    /// This postfix runs after that call, walks every player aircraft parked at
    /// the site, calls the same method once for each other aircraft, and keeps
    /// the largest value of each field. The chosen aircraft's values are
    /// already in the fields, so it is not called again. A module therefore
    /// applies once, at its highest researched tier, no matter how many
    /// aircraft carry it. That is
    /// the rule for every module TFTV exposes, including the tiered ones, and
    /// it also counts an aircraft that contributed no soldiers.
    ///
    /// The nested call goes through Harmony, so the postfix guards against
    /// re-entering itself. TFTV's method also refreshes the Helios vest status
    /// defs at the end of every call; the merged snapshot is written back and
    /// that refresh is run once more so the vest defs match the merged value.
    ///
    /// The patch is installed at run time and does not reference TFTV.dll. If
    /// TFTV is absent, the install waits and retries on the next launch or
    /// deployment screen. If TFTV is present but the aircraft rework is off,
    /// its method clears the fields and returns; the merge writes the cleared
    /// values back and changes nothing.
    /// </summary>
    internal static class TacticalModuleMergePatch
    {
        private const string ModuleTypeName = "TFTV.AircraftReworkTacticalModules";
        private const string CheckMethodName = "CheckTacticallyRelevantModulesOnVehicle";
        private const string VestTypeName = "HeliosStatisChamber";
        private const string VestMethodName = "ImplementVestBuff";

        /// <summary>
        /// TFTV's module snapshot fields. The order follows the slots TFTV uses
        /// in TFTVAircraftReworkMain.InternalData.ModulesInTactical. Slots 11
        /// and 19 are never written by TFTV, so they have no field here.
        /// </summary>
        internal static readonly string[] ModuleFieldNames = new string[]
        {
            "_thunderBirdScannerPresent",
            "_captureDronesPresent",
            "_mistRepellerPresent",
            "_heliosStealthPresent",
            "_blimpMistPresent",
            "_heliosPresent",
            "_heliosNanotechPresent",
            "_thunderbirdGroundAttackWeaponPresent",
            "_blimpMutationLabFrenzyPresent",
            "_blimpPriestResearch",
            "_heliosVestBuff",
            "_thunderbirdWorkshopPresent",
            "_nestResearched",
            "_lairResearched",
            "_blimpMutationLabPresent",
            "_blimpMutationLabTier",
            "_heliosPanaceaTier",
            "_thunderbirdWorkshopTier"
        };

        private static Harmony _harmony;
        private static MethodInfo _checkMethod;
        private static FieldInfo[] _fields;
        private static MethodInfo _implementVestBuff;
        private static bool _merging;
        private static bool _reportedMissingTftv;
        private static bool _reportedInstallProblem;

        internal static void Initialize(Harmony harmony)
        {
            _harmony = harmony;
            TryInstall();
        }

        /// <summary>
        /// Resolves TFTV's method and fields and applies the postfix. Safe to
        /// call repeatedly; it returns immediately once the patch is in place.
        /// </summary>
        internal static void TryInstall()
        {
            if (_checkMethod != null || _harmony == null)
            {
                return;
            }

            try
            {
                Type moduleType = TftvReflection.FindType(ModuleTypeName);
                if (moduleType == null)
                {
                    if (TftvReflection.IsLoaded())
                    {
                        ReportInstallProblem("TFTV is loaded, but TFTV.AircraftReworkTacticalModules was not found; tactical aircraft modules stay with TFTV.");
                        return;
                    }

                    if (!_reportedMissingTftv)
                    {
                        _reportedMissingTftv = true;
                        Log.Info("TFTV is not loaded; tactical aircraft modules stay with the game. The module merge patch is retried on every mission launch or deployment screen.");
                    }

                    return;
                }

                MethodInfo check = moduleType.GetMethod(
                    CheckMethodName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(GeoVehicle), typeof(GeoMission) },
                    null);

                if (check == null || check.ReturnType != typeof(void))
                {
                    ReportInstallProblem("TFTV.AircraftReworkTacticalModules.CheckTacticallyRelevantModulesOnVehicle(GeoVehicle, GeoMission) was not found; tactical aircraft modules stay with TFTV.");
                    return;
                }

                FieldInfo[] fields = new FieldInfo[ModuleFieldNames.Length];
                for (int i = 0; i < ModuleFieldNames.Length; i++)
                {
                    string fieldName = ModuleFieldNames[i];
                    FieldInfo field = moduleType.GetField(
                        fieldName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                    if (field == null || field.FieldType != typeof(int))
                    {
                        ReportInstallProblem("TFTV's aircraft module field " + fieldName + " was not found as a static int field; tactical aircraft modules stay with TFTV.");
                        return;
                    }

                    fields[i] = field;
                }

                // Refuse to patch when TFTV has a static int field that this
                // build does not know. A partial merge would silently omit the
                // new module effect, so leave TFTV's single-aircraft behaviour
                // in place and let the next mod update add the field.
                FieldInfo[] staticFields = moduleType.GetFields(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                int staticIntFields = 0;
                foreach (FieldInfo staticField in staticFields)
                {
                    if (staticField.FieldType == typeof(int))
                    {
                        staticIntFields++;
                    }
                }

                if (staticIntFields != ModuleFieldNames.Length)
                {
                    ReportInstallProblem("TFTV.AircraftReworkTacticalModules has " + staticIntFields + " static int fields, but this build expects " + ModuleFieldNames.Length + "; tactical aircraft modules stay with TFTV. Update the mod for this TFTV version.");
                    return;
                }

                Type vestType = moduleType.GetNestedType(VestTypeName, BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo vest = vestType == null
                    ? null
                    : vestType.GetMethod(
                        VestMethodName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                        null,
                        Type.EmptyTypes,
                        null);

                if (vest == null || vest.ReturnType != typeof(void))
                {
                    ReportInstallProblem("TFTV.AircraftReworkTacticalModules.HeliosStatisChamber.ImplementVestBuff() was not found; tactical aircraft modules stay with TFTV.");
                    return;
                }

                MethodInfo postfix = typeof(TacticalModuleMergePatch).GetMethod(
                    "Postfix",
                    BindingFlags.NonPublic | BindingFlags.Static);

                _harmony.Patch(check, postfix: new HarmonyMethod(postfix));

                _checkMethod = check;
                _fields = fields;
                _implementVestBuff = vest;
                ModNotice.ClearPending();
                Log.Info("Tactical aircraft modules now merge from every player aircraft at the mission site (patched TFTV.AircraftReworkTacticalModules.CheckTacticallyRelevantModulesOnVehicle).");
            }
            catch (Exception ex)
            {
                ReportInstallProblem("Could not patch TFTV's tactical aircraft module snapshot.", ex);
            }
        }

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

            ModNotice.QueueModuleMismatch();
        }

        /// <summary>
        /// Runs after TFTV has filled the fields from the aircraft whose modules
        /// TFTV chose. The entries in __args are the same objects TFTV received.
        /// </summary>
        private static void Postfix(object[] __args)
        {
            if (_merging || _checkMethod == null || _fields == null || _implementVestBuff == null)
            {
                return;
            }

            try
            {
                GeoVehicle chosen = __args != null && __args.Length > 0 ? __args[0] as GeoVehicle : null;
                GeoMission mission = __args != null && __args.Length > 1 ? __args[1] as GeoMission : null;
                if (mission == null || mission.Site == null)
                {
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

                if (aircraft.Count == 0)
                {
                    if (chosen == null)
                    {
                        // TFTV cleared the fields before it returned, but it
                        // skipped the vest refresh because the vehicle was null.
                        // Reset the vest defs to match the cleared fields.
                        RefreshVestBuff();
                    }

                    return;
                }

                // The original call already wrote the chosen aircraft's values.
                int[] merged = ReadFields();
                int mergedCount = chosen != null ? 1 : 0;

                foreach (GeoVehicle vehicle in aircraft)
                {
                    if (ReferenceEquals(vehicle, chosen))
                    {
                        continue;
                    }

                    int[] snapshot = CaptureSnapshot(vehicle, mission);
                    if (snapshot == null)
                    {
                        continue;
                    }

                    MergeMax(merged, snapshot);
                    mergedCount++;
                }

                WriteFields(merged);
                RefreshVestBuff();

                int activeFields = 0;
                for (int i = 0; i < merged.Length; i++)
                {
                    if (merged[i] != 0)
                    {
                        activeFields++;
                    }
                }

                Log.Info(string.Format(
                    "Tactical modules for mission {0} merged from {1} aircraft at {2}; {3} nonzero module fields.",
                    mission.MissionDef != null ? mission.MissionDef.name : "?",
                    mergedCount,
                    mission.Site.Name,
                    activeFields));
            }
            catch (Exception ex)
            {
                Log.Error("Could not merge the tactical modules of the aircraft at the mission site.", ex);
            }
        }

        /// <summary>
        /// Calls TFTV's method for one more aircraft and reads the fields it
        /// leaves. The re-entry guard stops this patch from merging again while
        /// that call runs. A failure leaves the fields partly written, so the
        /// caller keeps its merged values and writes them back at the end.
        /// </summary>
        private static int[] CaptureSnapshot(GeoVehicle vehicle, GeoMission mission)
        {
            try
            {
                _merging = true;
                _checkMethod.Invoke(null, new object[] { vehicle, mission });
            }
            catch (Exception ex)
            {
                Log.Error("Could not read the tactical modules of one aircraft at the mission site.", ex);
                return null;
            }
            finally
            {
                _merging = false;
            }

            return ReadFields();
        }

        private static int[] ReadFields()
        {
            int[] values = new int[_fields.Length];
            for (int i = 0; i < _fields.Length; i++)
            {
                values[i] = (int)_fields[i].GetValue(null);
            }

            return values;
        }

        private static void WriteFields(int[] values)
        {
            for (int i = 0; i < _fields.Length; i++)
            {
                _fields[i].SetValue(null, values[i]);
            }
        }

        private static void RefreshVestBuff()
        {
            try
            {
                _implementVestBuff.Invoke(null, null);
            }
            catch (Exception ex)
            {
                Log.Error("Could not refresh the Helios vest status defs after merging the aircraft modules.", ex);
            }
        }

        /// <summary>
        /// Keeps the larger value of each module field. This is the rule that
        /// applies one module of each name at its highest tier, and gives no
        /// extra stack when several aircraft carry the same module.
        /// </summary>
        internal static void MergeMax(int[] target, int[] source)
        {
            if (target == null || source == null)
            {
                return;
            }

            int count = Math.Min(target.Length, source.Length);
            for (int i = 0; i < count; i++)
            {
                if (source[i] > target[i])
                {
                    target[i] = source[i];
                }
            }
        }
    }
}
