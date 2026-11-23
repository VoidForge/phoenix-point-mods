using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

/// <summary>
/// Applies the mod's Harmony patch to the real Assembly-CSharp in a plain .NET Framework
/// process and checks that every game member the mod calls still exists. It does not run
/// game code; it only needs the game's managed assemblies and, optionally, TFTV.dll.
///
///   PatchHarness.exe &lt;mod.dll&gt; &lt;managed dir&gt; &lt;harmony.dll&gt; [tftv.dll]
///
/// With TFTV.dll the harness also applies TFTV's own TacticalActor.StartTurn patch classes
/// and prints both mods' patches on that method, so a patch-order regression is visible.
/// </summary>
internal static class Program
{
    private static string _managedDir;

    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("usage: PatchHarness <mod.dll> <managed dir> <harmony.dll> [tftv.dll]");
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
        object harmony = Activator.CreateInstance(harmonyType, new object[] { "mist-repeller-fix-harness" });
        int failures = 0;

        Type patchClass = mod.GetTypes().FirstOrDefault(t => t.Name == "TacticalActorStartTurnPatch");
        if (patchClass == null)
        {
            Console.WriteLine("FAIL TacticalActorStartTurnPatch not found in " + modPath);
            return 1;
        }
        if (!TryApplyPatchClass(harmonyType, harmony, patchClass, patchClass.FullName))
        {
            failures++;
        }

        Type tacticalActor = game.GetType("PhoenixPoint.Tactical.Entities.TacticalActor", throwOnError: true);
        MethodInfo startTurn = tacticalActor.GetMethod("StartTurn", Type.EmptyTypes);
        CheckPatched(harmonyType, harmony, startTurn, "TacticalActor.StartTurn", ref failures);
        CheckPatchAssembly(harmonyType, harmony, startTurn, mod, "TacticalActor.StartTurn", ref failures);

        CheckMembers(game, ref failures);

        if (args.Length > 3)
        {
            string tftvPath = Path.GetFullPath(args[3]);
            Assembly tftv = Assembly.LoadFrom(tftvPath);
            ApplyTftvStartTurnPatches(harmonyType, harmony, tftv, ref failures);
            CheckPatched(harmonyType, harmony, startTurn, "TacticalActor.StartTurn (with TFTV)", ref failures);
            CheckPatchAssembly(harmonyType, harmony, startTurn, mod, "TacticalActor.StartTurn (with TFTV)", ref failures);
            CheckPatchAssembly(harmonyType, harmony, startTurn, tftv, "TacticalActor.StartTurn (with TFTV)", ref failures);
            CheckTftvMistWillPointPatch(harmonyType, harmony, tftv, game, mod, ref failures);
        }

        Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Checks every game type and member the mod reads or calls. A game update that renames
    /// one of them would make the mod log an error at runtime instead of doing its job, so
    /// the harness fails here first.
    /// </summary>
    private static void CheckMembers(Assembly game, ref int failures)
    {
        Type tacticalActor = game.GetType("PhoenixPoint.Tactical.Entities.TacticalActor", throwOnError: true);
        Type actorBase = game.GetType("PhoenixPoint.Tactical.Entities.TacticalActorBase", throwOnError: true);
        Type level = game.GetType("PhoenixPoint.Tactical.Levels.TacticalLevelController", throwOnError: true);
        Type applyAbility = game.GetType("PhoenixPoint.Tactical.Entities.Abilities.ApplyEffectAbility", throwOnError: true);
        Type applyDef = game.GetType("PhoenixPoint.Tactical.Entities.Abilities.ApplyEffectAbilityDef", throwOnError: true);
        Type target = game.GetType("PhoenixPoint.Tactical.Entities.Abilities.TacticalAbilityTarget", throwOnError: true);
        Type tacUtil = game.GetType("PhoenixPoint.Tactical.TacUtil", throwOnError: true);
        Type effect = game.GetType("Base.Entities.Effects.Effect", throwOnError: true);
        Type effectDef = game.GetType("Base.Entities.Effects.EffectDef", throwOnError: true);
        Type effectTarget = game.GetType("Base.Entities.Effects.EffectTarget", throwOnError: true);
        Type repo = game.GetType("Base.Defs.DefRepository", throwOnError: true);
        Type removeDef = game.GetType("PhoenixPoint.Tactical.Entities.Effects.RemoveTacticalVoxelEffectDef", throwOnError: true);
        Type voxelType = game.GetType("PhoenixPoint.Tactical.Levels.Mist.TacticalVoxelType", throwOnError: true);
        Type tacticalItem = game.GetType("PhoenixPoint.Tactical.Entities.Equipments.TacticalItem", throwOnError: true);
        Type tacticalItemDef = game.GetType("PhoenixPoint.Tactical.Entities.Equipments.TacticalItemDef", throwOnError: true);

        CheckMethod(tacticalActor, "GetAbilities", Type.EmptyTypes, "TacticalActor.GetAbilities<T>", ref failures, generic: true);
        CheckProperty(actorBase, "InPlay", "TacticalActorBase.InPlay", ref failures);
        CheckProperty(actorBase, "IsActive", "TacticalActorBase.IsActive", ref failures);
        CheckProperty(actorBase, "IsDead", "TacticalActorBase.IsDead", ref failures);
        CheckProperty(actorBase, "TacticalLevel", "TacticalActorBase.TacticalLevel", ref failures);
        CheckProperty(level, "IsLoadingSavedGame", "TacticalLevelController.IsLoadingSavedGame", ref failures);
        CheckProperty(level, "TurnIsPlaying", "TacticalLevelController.TurnIsPlaying", ref failures);

        CheckProperty(applyAbility, "ApplyEffectAbilityDef", "ApplyEffectAbility.ApplyEffectAbilityDef", ref failures);
        CheckProperty(applyAbility, "TacticalActorBase", "ApplyEffectAbility.TacticalActorBase", ref failures);
        CheckProperty(applyAbility, "Repo", "ApplyEffectAbility.Repo", ref failures);
        CheckProperty(applyAbility, "Source", "ApplyEffectAbility.Source (the granting item)", ref failures);
        CheckProperty(applyAbility, "HasValidTargets", "ApplyEffectAbility.HasValidTargets", ref failures);
        CheckMethod(applyAbility, "GetTargets", Type.EmptyTypes, "ApplyEffectAbility.GetTargets", ref failures);
        CheckProperty(tacticalItem, "TacticalItemDef", "TacticalItem.TacticalItemDef", ref failures);
        CheckProperty(tacticalItemDef, "name", "TacticalItemDef.name", ref failures);
        CheckMethod(applyAbility, "OnActorMovedInNewTile", new[]
        {
            actorBase,
            typeof(UnityEngine.Vector3),
            typeof(UnityEngine.Vector3)
        }, "ApplyEffectAbility.OnActorMovedInNewTile (private, move path)", ref failures);
        CheckMethod(actorBase, "SetTransform", new[]
        {
            typeof(UnityEngine.Vector3),
            typeof(UnityEngine.Quaternion)
        }, "TacticalActorBase.SetTransform (raises the move event)", ref failures);

        CheckField(applyDef, "EffectDef", "ApplyEffectAbilityDef.EffectDef", ref failures);
        CheckField(applyDef, "ApplyOnMove", "ApplyEffectAbilityDef.ApplyOnMove", ref failures);
        CheckField(applyDef, "ApplyOnStartTurn", "ApplyEffectAbilityDef.ApplyOnStartTurn", ref failures);
        CheckField(applyDef, "ApplyToAllTargets", "ApplyEffectAbilityDef.ApplyToAllTargets", ref failures);
        CheckField(applyDef, "Active", "ApplyEffectAbilityDef.Active", ref failures);

        CheckMethod(target, "ToEffectTarget", new[] { typeof(object) }, "TacticalAbilityTarget.ToEffectTarget", ref failures);
        CheckMethod(tacUtil, "GetActorEffectTarget", new[] { actorBase, typeof(object) }, "TacUtil.GetActorEffectTarget", ref failures);
        CheckMethod(effect, "Apply", new[] { repo, effectDef, effectTarget, typeof(object) }, "Effect.Apply", ref failures);
        CheckField(removeDef, "VoxelsToRemove", "RemoveTacticalVoxelEffectDef.VoxelsToRemove", ref failures);

        if (!Enum.IsDefined(voxelType, "Mist"))
        {
            Console.WriteLine("FAIL TacticalVoxelType.Mist is missing");
            failures++;
            return;
        }
        object mist = Enum.Parse(voxelType, "Mist");
        Console.WriteLine("ok   TacticalVoxelType.Mist = " + Convert.ToInt32(mist));
    }

    /// <summary>
    /// Applies TFTV's own patch classes for TacticalActor.StartTurn so the report shows
    /// whether both mods can attach to the same method. A TFTV patch class that refuses to
    /// apply here is reported as a warning because its Prepare may need game state that a
    /// plain .NET process does not have.
    /// </summary>
    private static void ApplyTftvStartTurnPatches(Type harmonyType, object harmony, Assembly tftv, ref int failures)
    {
        List<Type> patchClasses;
        try
        {
            patchClasses = tftv.GetTypes()
                .Where(t => t.FullName != null && t.FullName.Contains("TacticalActor_StartTurn"))
                .ToList();
        }
        catch (ReflectionTypeLoadException ex)
        {
            patchClasses = ex.Types.Where(t => t != null && t.FullName != null && t.FullName.Contains("TacticalActor_StartTurn")).ToList();
        }

        if (patchClasses.Count == 0)
        {
            Console.WriteLine("FAIL no TFTV TacticalActor_StartTurn patch classes found");
            failures++;
            return;
        }

        foreach (Type patchClass in patchClasses)
        {
            TryApplyPatchClass(harmonyType, harmony, patchClass, patchClass.FullName);
        }
    }

    private static void CheckTftvMistWillPointPatch(Type harmonyType, object harmony, Assembly tftv, Assembly game, Assembly mod, ref int failures)
    {
        Type patchClass = null;
        try
        {
            patchClass = tftv.GetTypes().FirstOrDefault(t => t.FullName != null && t.FullName.Contains("SkipFirstTurnMistEffectsPatch"));
        }
        catch (ReflectionTypeLoadException ex)
        {
            patchClass = ex.Types.FirstOrDefault(t => t != null && t.FullName != null && t.FullName.Contains("SkipFirstTurnMistEffectsPatch"));
        }

        Type tacticalActor = game.GetType("PhoenixPoint.Tactical.Entities.TacticalActor", throwOnError: true);
        MethodInfo applyMist = tacticalActor.GetMethod("ApplyMistEffects", BindingFlags.Instance | BindingFlags.NonPublic);

        if (patchClass == null || applyMist == null)
        {
            Console.WriteLine("FAIL TFTV's ApplyMistEffects patch or the method was not found");
            failures++;
            return;
        }

        if (!TryApplyPatchClass(harmonyType, harmony, patchClass, patchClass.FullName))
        {
            failures++;
            return;
        }
        CheckPatched(harmonyType, harmony, applyMist, "TacticalActor.ApplyMistEffects (with TFTV)", ref failures);
        CheckPatchAssembly(harmonyType, harmony, applyMist, tftv, "TacticalActor.ApplyMistEffects (with TFTV)", ref failures);

        // The mod works through StartTurn and must not patch ApplyMistEffects, so TFTV's
        // prefix on that method keeps the final say over the will point change.
        CheckPatchAssemblyAbsent(harmonyType, harmony, applyMist, mod, "TacticalActor.ApplyMistEffects (with TFTV)", ref failures);
    }

    private static void CheckPatchAssembly(Type harmonyType, object harmony, MethodBase method, Assembly expected, string label, ref int failures)
    {
        Patches patches = GetPatches(harmonyType, harmony, method);
        bool found = patches != null && AllPatches(patches).Any(p => p.PatchMethod.DeclaringType.Assembly == expected);
        if (!found)
        {
            Console.WriteLine("FAIL no patch from " + expected.GetName().Name + " on " + label);
            failures++;
            return;
        }
        Console.WriteLine("ok   " + expected.GetName().Name + " patch present on " + label);
    }

    private static void CheckPatchAssemblyAbsent(Type harmonyType, object harmony, MethodBase method, Assembly unexpected, string label, ref int failures)
    {
        Patches patches = GetPatches(harmonyType, harmony, method);
        if (patches != null && AllPatches(patches).Any(p => p.PatchMethod.DeclaringType.Assembly == unexpected))
        {
            Console.WriteLine("FAIL " + unexpected.GetName().Name + " unexpectedly patches " + label);
            failures++;
            return;
        }
        Console.WriteLine("ok   " + unexpected.GetName().Name + " does not patch " + label);
    }

    private static IEnumerable<Patch> AllPatches(Patches patches)
    {
        return patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers);
    }

    private static bool TryApplyPatchClass(Type harmonyType, object harmony, Type patchClass, string label)
    {
        try
        {
            MethodInfo createProcessor = harmonyType.GetMethod("CreateClassProcessor", new[] { typeof(Type) });
            object processor = createProcessor.Invoke(harmony, new object[] { patchClass });
            MethodInfo patch = processor.GetType().GetMethod("Patch", Type.EmptyTypes);
            patch.Invoke(processor, null);
            Console.WriteLine("ok   applied " + label);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL " + label + ": " + Unwrap(ex).Message);
            return false;
        }
    }

    private static void CheckPatched(Type harmonyType, object harmony, MethodBase method, string label, ref int failures)
    {
        Patches patches = method == null ? null : GetPatches(harmonyType, harmony, method);
        if (patches == null || !AllPatches(patches).Any())
        {
            Console.WriteLine("FAIL not patched: " + label);
            failures++;
            return;
        }

        Console.WriteLine("ok   " + label);
        Console.WriteLine("       prefixes:   " + Describe(patches.Prefixes));
        Console.WriteLine("       postfixes:  " + Describe(patches.Postfixes));
        Console.WriteLine("       transpilers:" + Describe(patches.Transpilers));
        Console.WriteLine("       finalizers: " + Describe(patches.Finalizers));
    }

    private static Patches GetPatches(Type harmonyType, object harmony, MethodBase method)
    {
        MethodInfo getPatchInfo = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) });
        return getPatchInfo.Invoke(null, new object[] { method }) as Patches;
    }

    private static string Describe(IEnumerable<Patch> patches)
    {
        List<string> parts = patches
            .Select(p => p.PatchMethod.DeclaringType.Name + "." + p.PatchMethod.Name + " [" + p.owner + "] priority " + p.priority)
            .ToList();
        return parts.Count == 0 ? " -" : string.Join("\n                   ", parts);
    }

    private static void CheckMethod(Type type, string name, Type[] parameters, string label, ref int failures, bool generic = false)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo method = type.GetMethods(flags).FirstOrDefault(m =>
            m.Name == name
            && (generic ? m.IsGenericMethodDefinition : !m.IsGenericMethodDefinition)
            && ParametersMatch(m, parameters));
        if (method == null)
        {
            Console.WriteLine("FAIL missing method: " + label);
            failures++;
            return;
        }
        Console.WriteLine("ok   " + label);
    }

    private static bool ParametersMatch(MethodInfo method, Type[] parameters)
    {
        ParameterInfo[] actual = method.GetParameters();
        if (actual.Length != parameters.Length)
        {
            return false;
        }
        for (int i = 0; i < actual.Length; i++)
        {
            if (actual[i].ParameterType != parameters[i])
            {
                return false;
            }
        }
        return true;
    }

    private static void CheckField(Type type, string name, string label, ref int failures)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (field == null)
        {
            Console.WriteLine("FAIL missing field: " + label);
            failures++;
            return;
        }
        Console.WriteLine("ok   " + label);
    }

    private static void CheckProperty(Type type, string name, string label, ref int failures)
    {
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (property == null)
        {
            Console.WriteLine("FAIL missing property: " + label);
            failures++;
            return;
        }
        Console.WriteLine("ok   " + label);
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