using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

/// <summary>
/// Applies the mod's three Harmony patch classes to the real Assembly-CSharp in a plain
/// .NET Framework process and reports which methods ended up patched, by whom and at which
/// priority. It does not run any game code; it only needs the game's managed assemblies.
///
///   patch-harness.exe <mod.dll> <managed dir> <harmony.dll> [tftv.dll]
///
/// When the TFTV assembly is given, its missionary center patch class is applied first, so
/// the report shows both mods' patches on the same methods and the order they will run in.
/// </summary>
internal static class Program
{
    private static string _managedDir;

    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("usage: patch-harness <mod.dll> <managed dir> <harmony.dll> [tftv.dll]");
            return 2;
        }

        string modPath = Path.GetFullPath(args[0]);
        _managedDir = Path.GetFullPath(args[1]);
        string harmonyPath = Path.GetFullPath(args[2]);

        AppDomain.CurrentDomain.AssemblyResolve += ResolveFromManaged;

        Assembly game = Assembly.LoadFrom(Path.Combine(_managedDir, "Assembly-CSharp.dll"));
        Assembly harmonyAssembly = Assembly.LoadFrom(harmonyPath);
        Assembly mod = Assembly.LoadFrom(modPath);

        Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony", throwOnError: true);
        object harmony = Activator.CreateInstance(harmonyType, new object[] { "better-missionary-center-harness" });
        int failures = 0;

        if (args.Length > 3)
        {
            string tftvPath = Path.GetFullPath(args[3]);
            Assembly tftv = Assembly.LoadFrom(tftvPath);
            Type tftvPatch = tftv.GetType("TFTV.MissionaryCenterPopulationDrainPatches");
            if (tftvPatch == null)
            {
                Console.WriteLine("FAIL TFTV.MissionaryCenterPopulationDrainPatches not found in " + tftvPath);
                return 1;
            }

            ApplyPatchClass(harmonyType, harmony, tftvPatch, "TFTV MissionaryCenterPopulationDrainPatches", ref failures);
        }

        string[] patchTypes = { "UpdatePerDayPatch", "GetPopulationChangePatch", "DrainPartSuppressionPatch" };
        foreach (string name in patchTypes)
        {
            Type type = mod.GetTypes().FirstOrDefault(t => t.Name == name);
            if (type == null)
            {
                Console.WriteLine("FAIL patch class not found: " + name);
                failures++;
                continue;
            }

            ApplyPatchClass(harmonyType, harmony, type, name, ref failures);
        }

        CheckDrainPartSetter(mod, ref failures);

        if (args.Length > 3)
        {
            CheckBaseRateResolves(mod, ref failures);
        }

        MethodInfo getPatchInfo = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) });
        Type geoHaven = game.GetType("PhoenixPoint.Geoscape.Entities.GeoHaven", throwOnError: true);
        Type zonesStats = game.GetType("PhoenixPoint.Geoscape.Entities.Sites.HavenZonesStats", throwOnError: true);

        CheckPatched(getPatchInfo, geoHaven.GetMethod("UpdatePerDay", Type.EmptyTypes), "GeoHaven.UpdatePerDay", ref failures);
        CheckPatched(
            getPatchInfo,
            geoHaven.GetMethod("GetPopulationChange", new[] { zonesStats.GetNestedType("HavenOnlyOutput") }),
            "GeoHaven.GetPopulationChange",
            ref failures);
        CheckPatched(getPatchInfo, zonesStats.GetMethod("get_PopulationDrainPart", Type.EmptyTypes), "HavenZonesStats.get_PopulationDrainPart", ref failures);

        Console.WriteLine(failures == 0 ? "All patch checks passed." : failures + " check(s) failed.");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Checks that the mod can write HavenZonesStats.PopulationDrainPart through its private
    /// setter, which is how it keeps the base drain out of a tick even if the getter is inlined
    /// into its callers.
    /// </summary>
    private static void CheckDrainPartSetter(Assembly mod, ref int failures)
    {
        Type run = mod.GetTypes().FirstOrDefault(t => t.Name == "ImmigrationRun");
        FieldInfo setter = run?.GetField("SetDrainPart", BindingFlags.Static | BindingFlags.NonPublic);

        if (setter == null)
        {
            Console.WriteLine("FAIL ImmigrationRun.SetDrainPart not found");
            failures++;
            return;
        }

        object value = setter.GetValue(null);
        if (value == null)
        {
            Console.WriteLine("FAIL PopulationDrainPart setter was not resolved");
            failures++;
            return;
        }

        Console.WriteLine("ok   PopulationDrainPart setter resolved through the private property setter");
    }

    /// <summary>
    /// Runs BaseDrainRate.Resolve() against the loaded TFTV assembly and checks that the
    /// private rate method was found, which is what the mod uses as the base rate.
    /// </summary>
    private static void CheckBaseRateResolves(Assembly mod, ref int failures)
    {
        Type baseRate = mod.GetTypes().FirstOrDefault(t => t.Name == "BaseDrainRate");
        MethodInfo resolve = baseRate?.GetMethod("Resolve", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo found = baseRate?.GetField("_tftvCalculate", BindingFlags.Static | BindingFlags.NonPublic);

        if (resolve == null || found == null)
        {
            Console.WriteLine("FAIL BaseDrainRate.Resolve or _tftvCalculate not found");
            failures++;
            return;
        }

        resolve.Invoke(null, null);
        MethodInfo tftvMethod = found.GetValue(null) as MethodInfo;
        if (tftvMethod == null)
        {
            Console.WriteLine("FAIL TFTV's CalculateDrainAmount was not resolved");
            failures++;
            return;
        }

        Console.WriteLine("ok   base rate resolves to " + tftvMethod.DeclaringType.FullName + "." + tftvMethod.Name
            + "(" + string.Join(", ", tftvMethod.GetParameters().Select(p => p.ParameterType.Name).ToArray()) + ")");
    }

    private static void ApplyPatchClass(Type harmonyType, object harmony, Type patchClass, string label, ref int failures)
    {
        try
        {
            MethodInfo createProcessor = harmonyType.GetMethod("CreateClassProcessor", new[] { typeof(Type) });
            object processor = createProcessor.Invoke(harmony, new object[] { patchClass });
            MethodInfo patch = processor.GetType().GetMethod("Patch", Type.EmptyTypes);
            patch.Invoke(processor, null);
            Console.WriteLine("ok   applied " + label);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FAIL " + label + ": " + Unwrap(ex).Message);
        }
    }

    private static void CheckPatched(MethodInfo getPatchInfo, MethodBase method, string label, ref int failures)
    {
        if (method == null)
        {
            Console.WriteLine("FAIL method not found: " + label);
            failures++;
            return;
        }

        Patches patches = getPatchInfo.Invoke(null, new object[] { method }) as Patches;
        if (patches == null)
        {
            Console.WriteLine("FAIL not patched: " + label);
            failures++;
            return;
        }

        Console.WriteLine("ok   " + label);
        Console.WriteLine("       prefixes:   " + Describe(patches.Prefixes));
        Console.WriteLine("       postfixes:  " + Describe(patches.Postfixes));
        Console.WriteLine("       finalizers: " + Describe(patches.Finalizers));

        if (patches.Prefixes.Count == 0 && patches.Postfixes.Count == 0 && patches.Finalizers.Count == 0)
        {
            Console.WriteLine("FAIL no patch methods attached to " + label);
            failures++;
        }
    }

    private static string Describe(IEnumerable<Patch> patches)
    {
        List<string> parts = patches
            .Select(p => p.PatchMethod.DeclaringType.Name + "." + p.PatchMethod.Name + " [" + p.owner + "] priority " + p.priority)
            .ToList();
        return parts.Count == 0 ? "-" : string.Join("\n                   ", parts);
    }

    private static Exception Unwrap(Exception ex)
    {
        while (ex is TargetInvocationException && ex.InnerException != null)
        {
            ex = ex.InnerException;
        }

        return ex;
    }

    private static Assembly ResolveFromManaged(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name + ".dll";
        string path = Path.Combine(_managedDir, name);
        return File.Exists(path) ? Assembly.LoadFrom(path) : null;
    }
}
