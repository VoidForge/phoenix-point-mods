using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Base.Defs;
using Code.PhoenixPoint.Tactical.Entities.Equipments;
using PhoenixPoint.Common.Entities.Addons;
using PhoenixPoint.Common.Entities.GameTags;
using PhoenixPoint.Tactical.Entities.Equipments;
using PhoenixPoint.Tactical.Entities.Weapons;

// Headless checks for TFTV Vests Unlocked.
//
//   Harness.exe <modDll> <gameDir>
//
// The harness loads the mod and the game assemblies, then drives the two def
// sweeps on uninitialised def objects. It cannot load a level: DefRepository is a
// MonoBehaviour and the defs it holds are Unity assets, so the sweeps are called
// directly with plain def objects. That covers the slot and tag rules the sweeps
// apply, not the level-setup hooks that call them.
internal static class Program
{
	private static string[] _probeDirs;

	private static int _failures;

	private static int Main(string[] args)
	{
		if (args.Length < 2)
		{
			Console.WriteLine("usage: Harness.exe <modDll> <gameDir>");
			return 2;
		}

		string modDll = Path.GetFullPath(args[0]);
		string gameDir = Path.GetFullPath(args[1]);
		string managed = Path.Combine(gameDir, "PhoenixPointWin64_Data", "Managed");
		_probeDirs = new string[3]
		{
			Path.GetDirectoryName(modDll),
			managed,
			Path.Combine(gameDir, "ModSDK")
		};
		AppDomain.CurrentDomain.AssemblyResolve += Resolve;

		try
		{
			Run(modDll);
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

	private static void Run(string modDll)
	{
		Assembly mod = Assembly.LoadFrom(modDll);
		Type rulesType = mod.GetType("TFTVVestsUnlocked.MountRules", throwOnError: false);
		Check("MountRules type exists", rulesType != null);
		Check("MountRules clears mount filters", rulesType.GetMethod("ClearMountFilters", BindingFlags.Instance | BindingFlags.NonPublic) != null);
		Check("MountRules completes mutation slots", rulesType.GetMethod("CompleteMutationSlots", BindingFlags.Instance | BindingFlags.NonPublic) != null);
		Check("mount restriction entry point exists", mod.GetType("TFTVVestsUnlocked.MountRestriction", throwOnError: false) != null);
		Check("old vest-only sweep is gone", mod.GetType("TFTVVestsUnlocked.VestRestriction", throwOnError: false) == null);

		Defs defs = new Defs();
		object rules = NewRules(rulesType, defs);

		// The mutation torso starts with no mount slots. Regular armour in the torso
		// slot provides the vest and launcher slots, so both must be copied over.
		int added = (int)Invoke(rulesType, rules, "CompleteMutationSlots", defs.MutationTag);
		Check("mutation gains the vest and launcher mounts", added == 2);
		Check("mutation now provides the vest slot", ProvidesSlot(defs.MutationTorso, defs.VestSlot));
		Check("mutation now provides the launcher slot", ProvidesSlot(defs.MutationTorso, defs.LauncherSlot));
		Check("bionic torso is untouched", defs.BionicTorso.ProvidedSlots == null || defs.BionicTorso.ProvidedSlots.Length == 0);
		Check("regular torso is untouched", defs.RegularTorso.ProvidedSlots.Length == 2);
		Check("mutation slot completion is idempotent", (int)Invoke(rulesType, rules, "CompleteMutationSlots", defs.MutationTag) == 0);

		// A filtered vest cannot attach to a mutation that does not carry the filter
		// tag. The engine's own IsCompatibleWith is not used here: it starts with
		// "addonDef == null", which is true for a def object that has no native
		// Unity side, so it would report compatibility for every input.
		Check("mutation does not carry the vest filter tag", !defs.MutationTorso.Tags.Contains(defs.FilterTag));
		Check("vest filter is still set before the sweep", defs.Vest.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);

		int cleared = (int)Invoke(rulesType, rules, "ClearMountFilters");
		Check("two infantry mounts lose their filters", cleared == 2);
		Check("vest filter is cleared", defs.Vest.RequiredSlotBinds[0].GameTagFilter == null);
		Check("launcher filter is cleared", defs.Launcher.RequiredSlotBinds[0].GameTagFilter == null);
		Check("vehicle mount keeps its filter", defs.VehicleWeapon.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);
		Check("non-mount item keeps its filter", defs.HandItem.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);
		Check("unfiltered mount is unchanged", defs.PlainMount.RequiredSlotBinds[0].GameTagFilter == null);

		// The two conditions the engine checks are now met for a mutation: no
		// filter tag and a provided slot.
		Check("mutation provides the slot the vest requires", ProvidesSlot(defs.MutationTorso, defs.VestSlot));
		Check("vest requires the mutation's provided slot", defs.Vest.RequiredSlotBinds[0].RequiredSlot == defs.VestSlot);
		Check("sweep is idempotent", (int)Invoke(rulesType, rules, "ClearMountFilters") == 0);

		Check("vehicle equipment is detected by IVehicleEquipment", defs.VehicleWeapon is IVehicleEquipment);
		Check("infantry armour is not vehicle equipment", !(defs.RegularTorso is IVehicleEquipment));

		Console.WriteLine("counts: mutation slots added=" + added + ", mount filters cleared=" + cleared);
	}

	private static object NewRules(Type rulesType, Defs defs)
	{
		object[] args = new object[]
		{
			new List<TacticalItemDef>(defs.All),
			defs.HeadSlot,
			defs.TorsoSlot,
			defs.LegsSlot
		};
		return Activator.CreateInstance(rulesType, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null);
	}

	private static object Invoke(Type rulesType, object rules, string method, params object[] args)
	{
		MethodInfo info = rulesType.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
		return info.Invoke(rules, args);
	}

	private static bool ProvidesSlot(TacticalItemDef item, AddonSlotDef slot)
	{
		if (item.ProvidedSlots == null)
		{
			return false;
		}

		foreach (AddonDef.ProvidedSlotBind bind in item.ProvidedSlots)
		{
			if (ReferenceEquals(bind.ProvidedSlot, slot))
			{
				return true;
			}
		}

		return false;
	}

	private static void Check(string name, bool ok)
	{
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
		if (!ok)
		{
			_failures++;
		}
	}

	private static T New<T>() where T : class
	{
		return (T)FormatterServices.GetUninitializedObject(typeof(T));
	}

	private sealed class Defs
	{
		public readonly AddonSlotDef HeadSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef TorsoSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef LegsSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef VestSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef LauncherSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef HelmetMountSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef BootSlot = New<AddonSlotDef>();

		public readonly AddonSlotDef HandSlot = New<AddonSlotDef>();

		public readonly GameTagDef FilterTag = New<GameTagDef>();

		public readonly GameTagDef MutationTag = New<GameTagDef>();

		public readonly GameTagDef BionicTag = New<GameTagDef>();

		public readonly TacticalItemDef RegularTorso;

		public readonly TacticalItemDef RegularHelmet;

		public readonly TacticalItemDef RegularLegs;

		public readonly TacticalItemDef MutationTorso;

		public readonly TacticalItemDef BionicTorso;

		public readonly TacticalItemDef Vest;

		public readonly TacticalItemDef Launcher;

		public readonly WeaponDef HandItem;

		public readonly TacticalItemDef PlainMount;

		public readonly GroundVehicleWeaponDef VehicleWeapon;

		public readonly List<TacticalItemDef> All = new List<TacticalItemDef>();

		public Defs()
		{
			RegularTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, new[] { Provision(VestSlot), Provision(LauncherSlot) });
			RegularHelmet = Item<TacticalItemDef>(false, null, new[] { HeadSlot }, new[] { Provision(HelmetMountSlot) });
			RegularLegs = Item<TacticalItemDef>(false, null, new[] { LegsSlot }, new[] { Provision(BootSlot) });

			MutationTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, null);
			MutationTorso.IsPermanentAugment = true;
			Tag(MutationTorso, MutationTag);

			BionicTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, null);
			BionicTorso.IsPermanentAugment = true;
			Tag(BionicTorso, BionicTag);

			Vest = Item<TacticalItemDef>(true, FilterTag, new[] { VestSlot }, null);
			Launcher = Item<TacticalItemDef>(true, FilterTag, new[] { LauncherSlot }, null);
			HandItem = Item<WeaponDef>(true, FilterTag, new[] { HandSlot }, null);
			PlainMount = Item<TacticalItemDef>(true, null, new[] { VestSlot }, null);
			VehicleWeapon = Item<GroundVehicleWeaponDef>(true, FilterTag, new[] { VestSlot }, null);

			All.AddRange(new TacticalItemDef[]
			{
				RegularTorso, RegularHelmet, RegularLegs, MutationTorso, BionicTorso,
				Vest, Launcher, PlainMount, HandItem, VehicleWeapon
			});
		}

		private static AddonDef.ProvidedSlotBind Provision(AddonSlotDef slot)
		{
			return new AddonDef.ProvidedSlotBind { ProvidedSlot = slot, AttachmentPointName = "EXT_Mount" };
		}

		private static void Tag(TacticalItemDef item, GameTagDef tag)
		{
			item.Tags = new GameTagsList();
			item.Tags.Merge(tag);
		}

		private static T Item<T>(bool filtered, GameTagDef filter, AddonSlotDef[] requiredSlots, AddonDef.ProvidedSlotBind[] provided) where T : TacticalItemDef
		{
			T item = New<T>();
			item.RequiredSlotBinds = requiredSlots
				.Select(slot => new AddonDef.RequiredSlotBind { RequiredSlot = slot, GameTagFilter = filtered ? filter : null })
				.ToArray();
			item.ProvidedSlots = provided ?? new AddonDef.ProvidedSlotBind[0];
			item.Tags = new GameTagsList();
			return item;
		}
	}
}