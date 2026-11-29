using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// Headless checks for the Multi-Team Missions mod.
//
//   Harness.exe <modDll> <gameDir> <tftvDll>
//
// It loads the game assemblies and TFTV.dll next to the mod, then checks the
// reflection contract the capture capacity patch relies on, tries to apply the
// patch, and exercises the slot arithmetic on plain data. It cannot run a live
// mission: GeoVehicle and GeoSite are MonoBehaviours, so no vehicle can be
// created outside Unity, and TFTV's static initializer needs the Unity player.
internal static class Program
{
    private static string[] _probeDirs;
    private static int _failures;

    private static readonly string[] KnownVehicleDefs = new string[]
    {
        "ANU_Blimp_Def", "ANU_Blimp_Def_12_Slots", "PP_MaskedManticore_Def", "PP_ManticoreMasked_Def_8_Slots",
        "NJ_Thunderbird_Def", "NJ_Thunderbird_Def_7_Slots",
        "PP_Manticore_Def", "PP_Manticore_Def_6_Slots",
        "SYN_Helios_Def", "SYN_Helios_Def_5_Slots"
    };

    private static readonly int[] KnownVehicleSlots = new int[] { 8, 8, 8, 8, 7, 7, 6, 6, 5, 5 };

    private static readonly string[] KnownModuleFields = new string[]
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

    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("usage: Harness.exe <modDll> <gameDir> <tftvDll>");
            return 2;
        }

        string modDll = Path.GetFullPath(args[0]);
        string gameDir = Path.GetFullPath(args[1]);
        string tftvDll = Path.GetFullPath(args[2]);
        string managed = Path.Combine(gameDir, "PhoenixPointWin64_Data", "Managed");
        _probeDirs = new string[]
        {
            Path.GetDirectoryName(modDll),
            managed,
            Path.Combine(gameDir, "ModSDK"),
            Path.GetDirectoryName(tftvDll)
        };

        AppDomain.CurrentDomain.AssemblyResolve += Resolve;

        try
        {
            Run(modDll, tftvDll);
        }
        catch (Exception ex)
        {
            Console.WriteLine("HARNESS ERROR: " + ex);
            _failures++;
        }

        Console.WriteLine(_failures == 0 ? "HARNESS PASS" : "HARNESS FAIL (" + _failures + ")");
        return _failures == 0 ? 0 : 1;
    }

    private static Assembly Resolve(object sender, ResolveEventArgs e)
    {
        string name = new AssemblyName(e.Name).Name + ".dll";
        foreach (string dir in _probeDirs)
        {
            if (dir == null)
            {
                continue;
            }

            string path = Path.Combine(dir, name);
            if (File.Exists(path))
            {
                return Assembly.LoadFrom(path);
            }
        }

        return null;
    }

    private static void Run(string modDll, string tftvDll)
    {
        // The mod resolves HarmonyLib lazily. Load 0Harmony first so the harness
        // observes the same assembly the game loads.
        Assembly harmonyAssembly = FindOrLoadHarmony();
        Check("0Harmony is available", harmonyAssembly != null);

        Assembly tftv = Assembly.LoadFrom(tftvDll);
        Type captureType = tftv.GetType("TFTV.TFTVCapturePandorans", false);
        Check("TFTV.TFTVCapturePandorans exists", captureType != null);
        if (captureType == null)
        {
            return;
        }

        MethodInfo check = captureType.GetMethod(
            "CheckCaptureCapability",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            null,
            new Type[] { typeof(PhoenixPoint.Geoscape.Entities.GeoMission) },
            null);
        Check("CheckCaptureCapability(GeoMission) exists and is static", check != null && check.IsStatic);
        Check("CheckCaptureCapability returns void", check != null && check.ReturnType == typeof(void));

        FieldInfo capacityField = captureType.GetField(
            "AircraftCaptureCapacity", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Check("AircraftCaptureCapacity is a static int", capacityField != null && capacityField.FieldType == typeof(int));

        FieldInfo scyllaField = captureType.GetField(
            "ScyllaCaptureModulePresent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Check("ScyllaCaptureModulePresent is a static bool", scyllaField != null && scyllaField.FieldType == typeof(bool));

        Check(
            "Type.GetType(\"TFTV.TFTVCapturePandorans, TFTV\") resolves",
            Type.GetType("TFTV.TFTVCapturePandorans, TFTV", false) == captureType);

        Type moduleType = tftv.GetType("TFTV.AircraftReworkTacticalModules", false);
        Check("TFTV.AircraftReworkTacticalModules exists", moduleType != null);
        MethodInfo moduleCheck = moduleType == null
            ? null
            : moduleType.GetMethod(
                "CheckTacticallyRelevantModulesOnVehicle",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new Type[] { typeof(PhoenixPoint.Geoscape.Entities.GeoVehicle), typeof(PhoenixPoint.Geoscape.Entities.GeoMission) },
                null);
        Check("CheckTacticallyRelevantModulesOnVehicle(GeoVehicle, GeoMission) exists and is static", moduleCheck != null && moduleCheck.IsStatic);
        Check("CheckTacticallyRelevantModulesOnVehicle returns void", moduleCheck != null && moduleCheck.ReturnType == typeof(void));

        Assembly mod = Assembly.LoadFrom(modDll);
        Type patchType = mod.GetType("MultiTeamMissions.CaptureCapacityPatch", false);
        Check("MultiTeamMissions.CaptureCapacityPatch exists", patchType != null);
        if (patchType == null || check == null || capacityField == null || scyllaField == null)
        {
            return;
        }

        CheckSuppressionOffGameState();
        InstallPatch(patchType, check, captureType, harmonyAssembly);
        CheckSlotTables(patchType);
        CheckSumming(patchType);
        CheckPostfixIsSafe(patchType);

        Type modulePatchType = mod.GetType("MultiTeamMissions.TacticalModuleMergePatch", false);
        Check("MultiTeamMissions.TacticalModuleMergePatch exists", modulePatchType != null);
        Check("MultiTeamMissions.TftvReflection exists", mod.GetType("MultiTeamMissions.TftvReflection", false) != null);
        if (modulePatchType == null || moduleType == null || moduleCheck == null)
        {
            return;
        }

        CheckModuleContract(moduleType, modulePatchType);
        CheckModuleMergeMath(modulePatchType);
        InstallModulePatch(modulePatchType, moduleCheck, moduleType, harmonyAssembly);
        CheckModulePostfixIsSafe(modulePatchType);
        CheckModNotice(mod, harmonyAssembly);
    }

    private static void InstallPatch(Type patchType, MethodInfo check, Type captureType, Assembly harmonyAssembly)
    {
        if (harmonyAssembly == null)
        {
            return;
        }

        Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony");
        Type harmonyMethodType = harmonyAssembly.GetType("HarmonyLib.HarmonyMethod");
        object harmony = Activator.CreateInstance(harmonyType, new object[] { "MultiTeamMissionsHarness" });

        MethodInfo initialize = patchType.GetMethod("Initialize", BindingFlags.NonPublic | BindingFlags.Static);
        Check("CaptureCapacityPatch.Initialize(Harmony) exists", initialize != null);
        if (initialize == null)
        {
            return;
        }

        // Harmony prepares the target type when it applies a patch, which runs
        // TFTV's static initializer. Outside the game that initializer calls
        // GameUtl.Game() and fails. Test the initializer directly rather than
        // matching an exception message, so the outcome does not depend on the
        // machine's language.
        bool initializerNeedsUnity = TryRunStaticInitializer(captureType) != null;

        initialize.Invoke(null, new object[] { harmony });

        object info = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) })
            .Invoke(harmony, new object[] { check });

        Check("the postfix is attached to CheckCaptureCapability", info != null);
        if (initializerNeedsUnity)
        {
            Console.WriteLine("      NOTE: TFTV's type initializer needs the Unity player, so this harness cannot invoke the method. Harmony attaches the postfix from metadata alone.");
        }

        // Harmony accepts the postfix signature and injects __args: patch a
        // stand-in method with the same one-argument shape and call it. The
        // postfix body stops at its install guard here, so this proves the
        // signature and the invocation, not the summing.
        MethodInfo standIn = typeof(StandIn).GetMethod("CheckCaptureCapability");
        object err = TryAttach(harmonyType, harmonyMethodType, harmony, standIn, patchType);
        Check("Harmony accepts the postfix's __args injection", err == null);
        if (err == null)
        {
            try
            {
                StandIn.CheckCaptureCapability(null);
                Check("the postfix runs on a patched stand-in without throwing", true);
            }
            catch (Exception ex)
            {
                Check("the postfix runs on a patched stand-in without throwing (" + ex.GetType().Name + ": " + ex.Message + ")", false);
            }
        }
    }

    private static Exception TryRunStaticInitializer(Type type)
    {
        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static object TryAttach(Type harmonyType, Type harmonyMethodType, object harmony, MethodInfo target, Type patchType)
    {
        MethodInfo postfixMethod = patchType.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        return TryAttach(harmonyType, harmonyMethodType, harmony, target, postfixMethod);
    }

    private static object TryAttach(Type harmonyType, Type harmonyMethodType, object harmony, MethodInfo target, MethodInfo postfixMethod)
    {
        object harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { postfixMethod });
        MethodInfo patch = harmonyType.GetMethod(
            "Patch",
            new[] { typeof(MethodBase), harmonyMethodType, harmonyMethodType, harmonyMethodType, harmonyMethodType });
        try
        {
            patch.Invoke(harmony, new object[] { target, null, harmonyMethod, null, null });
            return null;
        }
        catch (Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null)
            {
                ex = ex.InnerException;
            }

            return ex;
        }
    }

    /// <summary>
    /// Stand-in for TFTV's method: same one-argument shape, but a plain static
    /// method Harmony can detour outside the game.
    /// </summary>
    internal static class StandIn
    {
        public static void CheckCaptureCapability(PhoenixPoint.Geoscape.Entities.GeoMission mission)
        {
        }
    }

    /// <summary>
    /// Stand-in for TFTV's module method: same two-argument shape, but a plain
    /// static method Harmony can detour outside the game.
    /// </summary>
    internal static class ModuleStandIn
    {
        public static void CheckTacticallyRelevantModulesOnVehicle(
            PhoenixPoint.Geoscape.Entities.GeoVehicle vehicle,
            PhoenixPoint.Geoscape.Entities.GeoMission mission)
        {
        }
    }

    private static void CheckSlotTables(Type patchType)
    {
        MethodInfo slotsForDef = patchType.GetMethod("CaptureSlotsForVehicleDefName", BindingFlags.NonPublic | BindingFlags.Static);
        Check("CaptureSlotsForVehicleDefName(string) exists", slotsForDef != null);
        if (slotsForDef == null)
        {
            return;
        }

        for (int i = 0; i < KnownVehicleDefs.Length; i++)
        {
            int actual = (int)slotsForDef.Invoke(null, new object[] { KnownVehicleDefs[i] });
            Check(KnownVehicleDefs[i] + " gives " + KnownVehicleSlots[i] + " slots (got " + actual + ")", actual == KnownVehicleSlots[i]);
        }

        Check("an unknown def gives 0 slots", (int)slotsForDef.Invoke(null, new object[] { "SomeOtherMod_Dropship_Def" }) == 0);
        Check("a null def name gives 0 slots", (int)slotsForDef.Invoke(null, new object[] { null }) == 0);

        MethodInfo slotsForAircraft = patchType.GetMethod("CaptureSlotsForAircraft", BindingFlags.NonPublic | BindingFlags.Static);
        Check("CaptureSlotsForAircraft(string, bool) exists", slotsForAircraft != null);
        if (slotsForAircraft == null)
        {
            return;
        }

        // Manticore (6) without the module, Thunderbird (7) with it, Helios (5) without.
        int manticore = (int)slotsForAircraft.Invoke(null, new object[] { "PP_Manticore_Def", false });
        int thunderbirdWithModule = (int)slotsForAircraft.Invoke(null, new object[] { "NJ_Thunderbird_Def", true });
        int helios = (int)slotsForAircraft.Invoke(null, new object[] { "SYN_Helios_Def", false });
        int summed = manticore + thunderbirdWithModule + helios;
        Check("Manticore alone gives 6 (TFTV's single-aircraft value)", manticore == 6);
        Check("Thunderbird with the Scylla module gives 15", thunderbirdWithModule == 15);
        Check("three aircraft sum to 26 instead of 6", summed == 26);
    }

    private static void CheckSumming(Type patchType)
    {
        MethodInfo sum = patchType.GetMethod("SumCaptureSlots", BindingFlags.NonPublic | BindingFlags.Static);
        Check("SumCaptureSlots(IList<string>, IList<bool>, out bool) exists", sum != null);
        if (sum == null)
        {
            return;
        }

        // Manticore with the Scylla module (6 + 8), Thunderbird (7), Helios (5).
        object[] args = new object[]
        {
            new List<string> { "PP_Manticore_Def", "NJ_Thunderbird_Def", "SYN_Helios_Def" },
            new List<bool> { true, false, false },
            false
        };
        int total = (int)sum.Invoke(null, args);
        Check("a Manticore with the module, a Thunderbird and a Helios sum to 26", total == 26);
        Check("the summed value reports that an aircraft carries the module", (bool)args[2]);

        args = new object[] { new List<string> { "SYN_Helios_Def" }, new List<bool> { false }, true };
        total = (int)sum.Invoke(null, args);
        Check("one Helios on its own sums to 5 (TFTV's single-aircraft value)", total == 5);
        Check("the summed value reports no module", !(bool)args[2]);

        args = new object[] { new List<string>(), new List<bool>(), true };
        total = (int)sum.Invoke(null, args);
        Check("no aircraft sums to 0", total == 0);
        Check("no aircraft reports no module", !(bool)args[2]);

        args = new object[] { null, null, true };
        total = (int)sum.Invoke(null, args);
        Check("a null aircraft list sums to 0", total == 0);

        // A def name list longer than the module list must not throw; the missing
        // entries count as aircraft without the module.
        args = new object[] { new List<string> { "PP_Manticore_Def", "PP_Manticore_Def" }, new List<bool> { false }, false };
        total = (int)sum.Invoke(null, args);
        Check("a shorter module list counts the rest as aircraft without the module", total == 12);
        Check("a shorter module list reports no module", !(bool)args[2]);

        args = new object[] { new List<string> { "SomeOtherMod_Dropship_Def", "PP_Manticore_Def" }, new List<bool> { true, false }, false };
        total = (int)sum.Invoke(null, args);
        Check("an unknown carrier contributes its 8 module slots only", total == 14);
    }

    private static void CheckPostfixIsSafe(Type patchType)
    {
        MethodInfo postfix = patchType.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        Check("Postfix(object[]) exists", postfix != null);
        if (postfix == null)
        {
            return;
        }

        ParameterInfo[] parameters = postfix.GetParameters();
        Check("Postfix takes exactly one object[] parameter", parameters.Length == 1 && parameters[0].ParameterType == typeof(object[]));
        Check("Postfix names it __args so Harmony injects the arguments", parameters.Length == 1 && parameters[0].Name == "__args");

        // These calls stop before touching TFTV's state. Reading TFTV's static
        // field here would run its type initializer, which needs the Unity player.
        try
        {
            postfix.Invoke(null, new object[] { null });
            postfix.Invoke(null, new object[] { new object[0] });
            postfix.Invoke(null, new object[] { new object[] { null } });
            postfix.Invoke(null, new object[] { new object[] { "not a mission" } });
            Check("Postfix ignores null and foreign arguments", true);
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Check("Postfix ignores null and foreign arguments (" + inner.GetType().Name + ")", false);
        }
    }

    private static void CheckModuleContract(Type moduleType, Type patchType)
    {
        FieldInfo namesField = patchType.GetField("ModuleFieldNames", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TacticalModuleMergePatch.ModuleFieldNames exists", namesField != null);
        if (namesField == null)
        {
            return;
        }

        string[] names = namesField.GetValue(null) as string[];
        Check("ModuleFieldNames is a string array", names != null);
        if (names == null)
        {
            return;
        }

        Check("ModuleFieldNames lists 18 module fields", names.Length == 18);
        Check("ModuleFieldNames has no duplicate names", names.Distinct().Count() == names.Length);

        FieldInfo[] tftvFields = moduleType.GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        int tftvIntFields = tftvFields.Count(field => field.FieldType == typeof(int));
        Check("TFTV.AircraftReworkTacticalModules has exactly 18 static int fields", tftvIntFields == 18);

        for (int i = 0; i < names.Length; i++)
        {
            bool known = i < KnownModuleFields.Length && names[i] == KnownModuleFields[i];
            Check("module field " + i + " is " + (i < KnownModuleFields.Length ? KnownModuleFields[i] : "?"), known);

            FieldInfo field = moduleType.GetField(
                names[i],
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Check("TFTV field " + names[i] + " is a static int", field != null && field.FieldType == typeof(int));
        }

        Type vestType = moduleType.GetNestedType("HeliosStatisChamber", BindingFlags.Public | BindingFlags.NonPublic);
        Check("TFTV HeliosStatisChamber nested type exists", vestType != null);
        MethodInfo vest = vestType == null
            ? null
            : vestType.GetMethod(
                "ImplementVestBuff",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                Type.EmptyTypes,
                null);
        Check("HeliosStatisChamber.ImplementVestBuff() exists and returns void", vest != null && vest.ReturnType == typeof(void));

        Type reflectionType = patchType.Assembly.GetType("MultiTeamMissions.TftvReflection", false);
        MethodInfo findType = reflectionType?.GetMethod("FindType", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo isLoaded = reflectionType?.GetMethod("IsLoaded", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TftvReflection.FindType(string) exists", findType != null);
        Check("TftvReflection.IsLoaded() exists", isLoaded != null);
        if (findType != null)
        {
            Check(
                "TftvReflection finds TFTV.AircraftReworkTacticalModules",
                (Type)findType.Invoke(null, new object[] { "TFTV.AircraftReworkTacticalModules" }) == moduleType);
        }

        if (isLoaded != null)
        {
            Check("TftvReflection reports the loaded TFTV assembly", (bool)isLoaded.Invoke(null, null));
        }
    }

    private static void CheckModuleMergeMath(Type patchType)
    {
        MethodInfo merge = patchType.GetMethod("MergeMax", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TacticalModuleMergePatch.MergeMax(int[], int[]) exists", merge != null);
        if (merge == null)
        {
            return;
        }

        int[] target = new int[] { 0, 1, 2, 0 };
        merge.Invoke(null, new object[] { target, new int[] { 1, 0, 3, -1 } });
        Check("MergeMax keeps the larger value of each field", target.SequenceEqual(new int[] { 1, 1, 3, 0 }));

        target = new int[] { 0, 0, 0 };
        merge.Invoke(null, new object[] { target, new int[] { 5 } });
        Check("MergeMax copies a shorter source and leaves the rest", target.SequenceEqual(new int[] { 5, 0, 0 }));

        target = new int[] { 5 };
        merge.Invoke(null, new object[] { target, new int[] { 1, 9 } });
        Check("MergeMax ignores a source longer than the target", target.SequenceEqual(new int[] { 5 }));

        target = new int[] { 0, 2, 0 };
        merge.Invoke(null, new object[] { target, new int[] { 0, 3, 0 } });
        Check("two copies of one tiered module keep the higher tier", target.SequenceEqual(new int[] { 0, 3, 0 }));

        target = new int[] { 0, 0, 0, 1 };
        merge.Invoke(null, new object[] { target, new int[] { 1, 0, 0, 0 } });
        Check("modules from two aircraft all stay on", target.SequenceEqual(new int[] { 1, 0, 0, 1 }));

        int[] fullTarget = new int[18];
        int[] fullSource = new int[18];
        for (int i = 0; i < fullSource.Length; i++)
        {
            fullSource[i] = i + 1;
        }
        merge.Invoke(null, new object[] { fullTarget, fullSource });
        Check("MergeMax covers all 18 module fields", fullTarget.SequenceEqual(fullSource));

        try
        {
            merge.Invoke(null, new object[] { null, new int[] { 1 } });
            merge.Invoke(null, new object[] { new int[] { 1 }, null });
            merge.Invoke(null, new object[] { null, null });
            Check("MergeMax ignores null arrays", true);
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Check("MergeMax ignores null arrays (" + inner.GetType().Name + ")", false);
        }
    }

    private static void CheckModulePostfixIsSafe(Type patchType)
    {
        MethodInfo postfix = patchType.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TacticalModuleMergePatch.Postfix(object[]) exists", postfix != null);
        if (postfix == null)
        {
            return;
        }

        ParameterInfo[] parameters = postfix.GetParameters();
        Check("TacticalModuleMergePatch.Postfix takes exactly one object[] parameter", parameters.Length == 1 && parameters[0].ParameterType == typeof(object[]));
        Check("TacticalModuleMergePatch.Postfix names it __args", parameters.Length == 1 && parameters[0].Name == "__args");

        // This runs after InstallModulePatch, so _checkMethod is set. The calls
        // read __args and stop at the null-mission guard. They do not read
        // TFTV's static fields, which would run its type initializer.
        try
        {
            postfix.Invoke(null, new object[] { null });
            postfix.Invoke(null, new object[] { new object[0] });
            postfix.Invoke(null, new object[] { new object[] { null } });
            postfix.Invoke(null, new object[] { new object[] { null, null } });
            postfix.Invoke(null, new object[] { new object[] { "not a vehicle", "not a mission" } });
            Check("module Postfix reads __args and ignores null and foreign arguments", true);
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Check("module Postfix reads __args and ignores null and foreign arguments (" + inner.GetType().Name + ")", false);
        }
    }

    private static void InstallModulePatch(Type patchType, MethodInfo check, Type moduleType, Assembly harmonyAssembly)
    {
        if (harmonyAssembly == null)
        {
            return;
        }

        Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony");
        object harmony = Activator.CreateInstance(harmonyType, new object[] { "MultiTeamMissionsModuleHarness" });

        MethodInfo initialize = patchType.GetMethod("Initialize", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TacticalModuleMergePatch.Initialize(Harmony) exists", initialize != null);
        if (initialize == null)
        {
            return;
        }

        bool initializerNeedsUnity = TryRunStaticInitializer(moduleType) != null;
        initialize.Invoke(null, new object[] { harmony });

        object info = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) })
            .Invoke(harmony, new object[] { check });

        Check("the module postfix is attached to CheckTacticallyRelevantModulesOnVehicle", info != null);
        if (initializerNeedsUnity)
        {
            Console.WriteLine("      NOTE: TFTV's type initializer needs the Unity player, so this harness cannot invoke the method. Harmony attaches the postfix from metadata alone.");
        }

        // Harmony accepts the module postfix's __args injection: patch a
        // two-argument stand-in and call it. The postfix stops at its mission
        // check here because the mission is null.
        Type harmonyMethodType = harmonyAssembly.GetType("HarmonyLib.HarmonyMethod");
        MethodInfo moduleStandIn = typeof(ModuleStandIn).GetMethod("CheckTacticallyRelevantModulesOnVehicle");
        MethodInfo modulePostfix = patchType.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        object moduleErr = TryAttach(harmonyType, harmonyMethodType, harmony, moduleStandIn, modulePostfix);
        Check("Harmony accepts the module postfix's __args injection", moduleErr == null);
        if (moduleErr == null)
        {
            try
            {
                ModuleStandIn.CheckTacticallyRelevantModulesOnVehicle(null, null);
                Check("the module postfix runs on a patched stand-in without throwing", true);
            }
            catch (Exception ex)
            {
                Check("the module postfix runs on a patched stand-in without throwing (" + ex.GetType().Name + ": " + ex.Message + ")", false);
            }
        }
    }

    private static void CheckModNotice(Assembly mod, Assembly harmonyAssembly)
    {
        Type noticeType = mod.GetType("MultiTeamMissions.ModNotice", false);
        Check("MultiTeamMissions.ModNotice exists", noticeType != null);
        Type patchType = mod.GetType("MultiTeamMissions.DeploymentNoticePatch", false);
        Check("MultiTeamMissions.DeploymentNoticePatch exists", patchType != null);

        if (noticeType == null || patchType == null)
        {
            return;
        }

        MethodInfo queue = noticeType.GetMethod("Queue", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo clear = noticeType.GetMethod("ClearPending", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo tryShow = noticeType.GetMethod("TryShow", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo postfix = patchType.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo pendingField = noticeType.GetField("_pending", BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo shownField = noticeType.GetField("_shown", BindingFlags.NonPublic | BindingFlags.Static);
        Check("ModNotice.Queue(string) exists", queue != null);
        Check("ModNotice.ClearPending() exists", clear != null);
        Check("ModNotice.TryShow() exists", tryShow != null);
        Check("DeploymentNoticePatch.Postfix() exists", postfix != null);

        MethodInfo enterState = typeof(PhoenixPoint.Geoscape.View.ViewStates.UIStateRosterDeployment)
            .GetMethod("EnterState", BindingFlags.NonPublic | BindingFlags.Instance);
        Check("UIStateRosterDeployment.EnterState exists", enterState != null);

        if (queue == null || clear == null)
        {
            return;
        }

        // Queue and clear without invoking TryShow: the harness has no game
        // message box, and the notice path is a UI concern.
        try
        {
            queue.Invoke(null, new object[] { "test notice" });
            clear.Invoke(null, null);
            Check("ModNotice queues and clears without the game UI", true);
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Check("ModNotice queues and clears without the game UI (" + inner.GetType().Name + ")", false);
        }

        // A warning that has been shown must not be queued again.
        if (pendingField != null && shownField != null)
        {
            try
            {
                pendingField.SetValue(null, null);
                shownField.SetValue(null, false);
                queue.Invoke(null, new object[] { "first notice" });
                shownField.SetValue(null, true);
                queue.Invoke(null, new object[] { "second notice" });
                Check("a shown notice is not queued again", (string)pendingField.GetValue(null) == "first notice");
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Check("a shown notice is not queued again (" + inner.GetType().Name + ")", false);
            }
            finally
            {
                shownField.SetValue(null, false);
                pendingField.SetValue(null, null);
            }
        }

        // ReportInstallProblem must queue the standard TFTV warning. It is the
        // only path between an install failure and ModNotice.
        Type modulePatchType = mod.GetType("MultiTeamMissions.TacticalModuleMergePatch", false);
        MethodInfo report = modulePatchType == null
            ? null
            : modulePatchType.GetMethod("ReportInstallProblem", BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo reportedField = modulePatchType == null
            ? null
            : modulePatchType.GetField("_reportedInstallProblem", BindingFlags.NonPublic | BindingFlags.Static);
        Check("TacticalModuleMergePatch.ReportInstallProblem exists", report != null);
        if (report != null && pendingField != null)
        {
            try
            {
                if (reportedField != null)
                {
                    reportedField.SetValue(null, false);
                }

                report.Invoke(null, new object[] { "test install problem", null });
                string queued = pendingField.GetValue(null) as string;
                Check(
                    "ReportInstallProblem queues the TFTV warning",
                    !string.IsNullOrEmpty(queued) && queued.Contains("TFTV"));
                clear.Invoke(null, null);
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Check("ReportInstallProblem queues the TFTV warning (" + inner.GetType().Name + ")", false);
            }
            finally
            {
                if (reportedField != null)
                {
                    reportedField.SetValue(null, false);
                }

                pendingField.SetValue(null, null);
            }
        }

        // Prove Harmony accepts the no-argument postfix on a stand-in with the
        // same shape as EnterState. The real UI state cannot be patched here:
        // its type reaches the Unity player, and the harness has none.
        MethodInfo noticeStandIn = typeof(NoticeStandIn).GetMethod("EnterState");
        if (harmonyAssembly != null && postfix != null && noticeStandIn != null)
        {
            Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony");
            Type harmonyMethodType = harmonyAssembly.GetType("HarmonyLib.HarmonyMethod");
            object harmony = Activator.CreateInstance(harmonyType, new object[] { "MultiTeamMissionsNoticeHarness" });
            object err = TryAttach(harmonyType, harmonyMethodType, harmony, noticeStandIn, postfix);
            Check("Harmony accepts the notice postfix on a stand-in EnterState", err == null);
            if (err == null)
            {
                object info = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) })
                    .Invoke(harmony, new object[] { noticeStandIn });
                Check("the notice postfix is attached to the stand-in EnterState", info != null);
            }
        }

        Console.WriteLine("      NOTE: the real UIStateRosterDeployment.EnterState cannot be patched in this harness because the UI state reaches the Unity player.");
    }

    /// <summary>
    /// Stand-in for the deployment state's protected override. The postfix takes
    /// no arguments, so this only proves Harmony accepts that shape.
    /// </summary>
    internal sealed class NoticeStandIn
    {
        public void EnterState()
        {
        }
    }

    private static Assembly FindOrLoadHarmony()
    {
        Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "0Harmony");
        if (loaded != null)
        {
            return loaded;
        }

        foreach (string dir in _probeDirs)
        {
            if (dir == null)
            {
                continue;
            }

            string path = Path.Combine(dir, "0Harmony.dll");
            if (File.Exists(path))
            {
                return Assembly.LoadFrom(path);
            }
        }

        return null;
    }

    private static void CheckSuppressionOffGameState()
    {
        // The mod must not reference TFTV at compile time.
        Assembly mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MultiTeamMissions");
        Check("the mod does not reference TFTV", mod != null && mod.GetReferencedAssemblies().All(r => r.Name != "TFTV"));
    }

    private static void Check(string what, bool ok)
    {
        if (!ok)
        {
            _failures++;
        }

        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
    }
}
