using System;
using System.Reflection;
using HarmonyLib;
using PhoenixPoint.Geoscape.Entities;
using UnityEngine;

namespace BetterMissionaryCenter
{
    /// <summary>
    /// The unmodified immigration amount for one haven pair, before the three factors.
    ///
    /// Vanilla GeoHaven.UpdatePerDay moves min(population, ceil(population * drainPart))
    /// from every haven in range. TFTV replaces that amount with
    /// TFTV.MissionaryCenterPopulationDrainPatches.CalculateDrainAmount, which skips
    /// havens of the missionary haven's own faction and cuts the amount to a tenth for a
    /// haven that is already below half of MinPopulationFunctioningHaven. That method is
    /// private, so it is called through reflection and the lookup is allowed to fail: the
    /// vanilla formula is then used and the failure is logged once.
    /// </summary>
    internal static class BaseDrainRate
    {
        private const string TftvPatchTypeName = "TFTV.MissionaryCenterPopulationDrainPatches";

        private const string TftvMethodName = "CalculateDrainAmount";

        // The assembly-qualified lookup is cheap whether TFTV is loaded or not.
        // AccessTools.TypeByName walks every type in every loaded assembly, so it is used as a
        // fallback only, in case TFTV renames its assembly, and only for the first attempts.
        private const int ScanAttemptBudget = 2;

        // OnModEnabled, the next level setup and the next level start. After those, TFTV is
        // either loaded or absent for the session.
        private const int MaxAttempts = 3;

        private static MethodInfo _tftvCalculate;

        private static bool _tftvLookupReported;

        private static bool _tftvCallFailed;

        private static int _attempts;

        internal static void Resolve()
        {
            if (_tftvCalculate != null || _tftvCallFailed || _attempts >= MaxAttempts)
            {
                return;
            }

            _attempts++;

            try
            {
                Type patchType = Type.GetType(TftvPatchTypeName + ", TFTV", false);
                if (patchType == null && _attempts <= ScanAttemptBudget)
                {
                    patchType = AccessTools.TypeByName(TftvPatchTypeName);
                }

                if (patchType == null)
                {
                    // Only report once the lookups have stopped, so an assembly that loads a
                    // moment later does not produce a misleading line.
                    if (_attempts >= MaxAttempts)
                    {
                        ReportLookup(null);
                    }

                    return;
                }

                MethodInfo method = AccessTools.DeclaredMethod(
                    patchType,
                    TftvMethodName,
                    new Type[] { typeof(GeoHaven), typeof(GeoHaven), typeof(float) });

                if (method == null)
                {
                    ReportLookup(patchType);
                    return;
                }

                _tftvCalculate = method;
                Log.Info("Using TFTV's " + TftvMethodName + " as the base immigration rate.");
            }
            catch (Exception ex)
            {
                Log.Error("Could not read TFTV's missionary drain rate; the vanilla formula will be used.", ex);
                _tftvCallFailed = true;
            }
        }

        internal static int Amount(GeoHaven missionaryHaven, GeoHaven source, float drainPart)
        {
            if (source == null || drainPart <= 0f)
            {
                return 0;
            }

            MethodInfo tftv = _tftvCalculate;
            if (tftv != null)
            {
                try
                {
                    object result = tftv.Invoke(null, new object[] { missionaryHaven, source, drainPart });
                    return result is int ? (int)result : 0;
                }
                catch (Exception ex)
                {
                    Log.Error("TFTV's missionary drain rate threw; falling back to the vanilla formula.", ex);
                    _tftvCalculate = null;
                    _tftvCallFailed = true;
                }
            }

            return Math.Min(source.Population, Mathf.CeilToInt((float)source.Population * drainPart));
        }

        private static void ReportLookup(Type patchType)
        {
            if (_tftvLookupReported)
            {
                return;
            }

            _tftvLookupReported = true;
            if (patchType == null)
            {
                Log.Info("TFTV's missionary center patches are not present; the vanilla immigration rate is the base rate.");
            }
            else
            {
                Log.Error("TFTV is loaded but " + TftvMethodName
                    + " was not found on " + TftvPatchTypeName
                    + "; the vanilla formula is used and TFTV's own guards are not applied.");
            }
        }
    }
}
