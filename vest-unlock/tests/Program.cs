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

		// The root cause of the 1.1.0/1.1.1 legs bug was resolving the legs body slot
		// from SharedData.HumanBodyPartsSlots, which points at Human_LegsAttachment_SlotDef.
		// The mod must carry the structural name instead.
		Type restrictionType = mod.GetType("TFTVVestsUnlocked.MountRestriction", throwOnError: false);
		FieldInfo namesField = restrictionType.GetField("BodySlotNames", BindingFlags.Static | BindingFlags.NonPublic);
		string[] bodySlotNames = (string[])namesField.GetValue(null);
		string[] expectedBodySlotNames = new string[]
		{
			"Human_Head_SlotDef", "Human_Torso_SlotDef", "Human_Legs_SlotDef",
			"Human_LeftArm_SlotDef", "Human_RightArm_SlotDef",
			"Human_LeftLeg_SlotDef", "Human_RightLeg_SlotDef",
			"Human_LeftHand_SlotDef", "Human_RightHand_SlotDef"
		};
		Check("nine human body slot names are declared", bodySlotNames.Length == 9);
		Check("body slot names match the installed list", expectedBodySlotNames.All(name => bodySlotNames.Contains(name)));
		Check("body slot names exclude the legs attachment mount", !bodySlotNames.Contains("Human_LegsAttachment_SlotDef"));

		Defs defs = new Defs();
		object rules = NewRules(rulesType, defs);

		// The torso mutation starts with no mount slots. The regular torso provides
		// mount slots and body-part slots; only the mount slots may be copied.
		int added = (int)Invoke(rulesType, rules, "CompleteMutationSlots", defs.MutationTag);
		Check("mutation gains vest, launcher and backpack mounts", added == 4);
		Check("torso mutation provides the vest slot", ProvidesSlot(defs.MutationTorso, defs.VestSlot));
		Check("torso mutation provides the launcher slot", ProvidesSlot(defs.MutationTorso, defs.LauncherSlot));
		Check("torso mutation provides the backpack slot", ProvidesSlot(defs.MutationTorso, defs.BackPackSlot));
		Check("legs mutation provides the boot slot", ProvidesSlot(defs.LegsMutation, defs.BootSlot));

		// Regression: Human_Torso_BodyPartDef provides Human_Head_SlotDef,
		// Human_LeftArm_SlotDef, Human_RightArm_SlotDef and Human_Legs_SlotDef.
		// Head and arms are health slots (DamageHandler.Slot); Human_Legs_SlotDef is
		// ParentItem, so it is caught by the resolved body-slot list. Copying any of
		// them lets Addon.AttachFullyTo attach that body part under the torso
		// mutation instead of the chassis.
		Check("torso mutation does not provide the head slot", !ProvidesSlot(defs.MutationTorso, defs.HeadSlot));
		Check("torso mutation does not provide the legs slot", !ProvidesSlot(defs.MutationTorso, defs.LegsSlot));
		Check("torso mutation does not provide the left arm slot", !ProvidesSlot(defs.MutationTorso, defs.LeftArmSlot));
		Check("torso mutation does not provide the right arm slot", !ProvidesSlot(defs.MutationTorso, defs.RightArmSlot));

		// Backstop: a body slot not in the resolved list but shaped like the real
		// legs slot (SlotName "Legs", ParentItem) must still not be copied.
		Check("torso mutation does not provide a displaced legs slot", !ProvidesSlot(defs.MutationTorso, defs.DisplacedLegsSlot));

		// The legs mutation must be recognised from Human_Legs_SlotDef. Its donor
		// provides the boot mount and the left/right leg body slots; only the mount
		// is copied.
		Check("legs mutation does not provide the left leg slot", !ProvidesSlot(defs.LegsMutation, defs.LeftLegSlot));
		Check("legs mutation does not provide the right leg slot", !ProvidesSlot(defs.LegsMutation, defs.RightLegSlot));

		// A bionic body part is a permanent augment and must not be used as a donor.
		// BionicTorso provides its own mount slot, so removing that filter would add
		// the bionic mount to the mutation and fail these two checks.
		Check("bionic donor mount is not copied", !ProvidesSlot(defs.MutationTorso, defs.BionicMountSlot));
		Check("bionic torso keeps only its own slot", defs.BionicTorso.ProvidedSlots.Length == 1);
		Check("regular torso is untouched", defs.RegularTorso.ProvidedSlots.Length == 7);
		Check("mutation slot completion is idempotent", (int)Invoke(rulesType, rules, "CompleteMutationSlots", defs.MutationTag) == 0);

		// Precondition for the clear checks below. The engine's own IsCompatibleWith
		// is not used here: it starts with "addonDef == null", which is true for a
		// def object that has no native Unity side, so it would report compatibility
		// for every input.
		Check("vest filter is set before the sweep", defs.Vest.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);

		int cleared = (int)Invoke(rulesType, rules, "ClearMountFilters");
		Check("three infantry mounts lose their filters", cleared == 3);
		Check("vest filter is cleared", defs.Vest.RequiredSlotBinds[0].GameTagFilter == null);
		Check("launcher filter is cleared", defs.Launcher.RequiredSlotBinds[0].GameTagFilter == null);
		Check("backpack filter is cleared", defs.Backpack.RequiredSlotBinds[0].GameTagFilter == null);
		Check("body-part item keeps its filter", defs.Helmet.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);
		Check("non-mount item keeps its filter", defs.WeaponSlotItem.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);
		Check("vehicle mount keeps its filter", defs.VehicleWeapon.RequiredSlotBinds[0].GameTagFilter == defs.FilterTag);
		Check("unfiltered mount is unchanged", defs.PlainMount.RequiredSlotBinds[0].GameTagFilter == null);

		Check("sweep is idempotent", (int)Invoke(rulesType, rules, "ClearMountFilters") == 0);

		Console.WriteLine("counts: mutation slots added=" + added + ", mount filters cleared=" + cleared);
	}

	private static object NewRules(Type rulesType, Defs defs)
	{
		object[] args = new object[]
		{
			new List<TacticalItemDef>(defs.All),
			defs.BodySlots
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
		// The nine structural human body slots, with the SlotName and DamageHandler
		// values read from the installed assets. Head, torso and the arm/leg sub
		// slots are health slots (DamageHandler.Slot); Human_Legs_SlotDef and the
		// hand slots are ParentItem.
		public readonly ItemSlotDef HeadSlot = Slot("Head", DamageHandler.Slot);

		public readonly ItemSlotDef TorsoSlot = Slot("Torso", DamageHandler.Slot);

		public readonly ItemSlotDef LegsSlot = Slot("Legs", DamageHandler.ParentItem);

		public readonly ItemSlotDef LeftArmSlot = Slot("LeftArm", DamageHandler.Slot);

		public readonly ItemSlotDef RightArmSlot = Slot("RightArm", DamageHandler.Slot);

		public readonly ItemSlotDef LeftLegSlot = Slot("LeftLeg", DamageHandler.Slot);

		public readonly ItemSlotDef RightLegSlot = Slot("RightLeg", DamageHandler.Slot);

		public readonly ItemSlotDef LeftHandSlot = Slot("LeftHand", DamageHandler.ParentItem);

		public readonly ItemSlotDef RightHandSlot = Slot("RightHand", DamageHandler.ParentItem);

		// Mount slots: an attached item takes or shares the damage, not the actor.
		// Vest, launcher and backpack share SlotName "BackPack" in the installed
		// data, as Human_BackPack_SlotDef and Human_MechArm_SlotDef do.
		public readonly ItemSlotDef VestSlot = Slot("BackPack", DamageHandler.AttachedItem);

		public readonly ItemSlotDef LauncherSlot = Slot("BackPack", DamageHandler.AttachedItem);

		public readonly ItemSlotDef BackPackSlot = Slot("BackPack", DamageHandler.AttachedItem);

		public readonly ItemSlotDef HelmetMountSlot = Slot("HeadAttachment", DamageHandler.AttachedItem);

		public readonly ItemSlotDef BootSlot = Slot("LegsAttachment", DamageHandler.AttachedItem);

		public readonly ItemSlotDef WeaponSlot = Slot("WeaponMount", DamageHandler.AttachedItem);

		// A mount only a bionic body part provides. A bionic torso must not donate it.
		public readonly ItemSlotDef BionicMountSlot = Slot("BionicMount", DamageHandler.AttachedItem);

		// A body slot that is not in the resolved list but is shaped like the real
		// legs slot. The SlotName backstop must still refuse to copy it.
		public readonly ItemSlotDef DisplacedLegsSlot = Slot("Legs", DamageHandler.ParentItem);

		public readonly GameTagDef FilterTag = New<GameTagDef>();

		public readonly GameTagDef MutationTag = New<GameTagDef>();

		public readonly GameTagDef BionicTag = New<GameTagDef>();

		public readonly List<AddonSlotDef> BodySlots;

		public readonly TacticalItemDef RegularTorso;

		public readonly TacticalItemDef StrayTorso;

		public readonly TacticalItemDef RegularHelmet;

		public readonly TacticalItemDef RegularLegs;

		public readonly TacticalItemDef MutationTorso;

		public readonly TacticalItemDef LegsMutation;

		public readonly TacticalItemDef BionicTorso;

		public readonly TacticalItemDef Vest;

		public readonly TacticalItemDef Launcher;

		public readonly TacticalItemDef Backpack;

		public readonly TacticalItemDef Helmet;

		public readonly TacticalItemDef PlainMount;

		public readonly WeaponDef WeaponSlotItem;

		public readonly GroundVehicleWeaponDef VehicleWeapon;

		public readonly List<TacticalItemDef> All = new List<TacticalItemDef>();

		public Defs()
		{
			BodySlots = new List<AddonSlotDef>
			{
				HeadSlot, TorsoSlot, LegsSlot, LeftArmSlot, RightArmSlot,
				LeftLegSlot, RightLegSlot, LeftHandSlot, RightHandSlot
			};

			// The base human torso behaves like Human_Torso_BodyPartDef in the
			// installed game: it provides the head, arm and legs body slots as well as
			// torso mount slots.
			RegularTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, new[]
			{
				Provision(VestSlot), Provision(LauncherSlot), Provision(BackPackSlot),
				Provision(HeadSlot), Provision(LegsSlot), Provision(LeftArmSlot), Provision(RightArmSlot)
			});

			// A second torso donor that provides a body slot missing from the resolved
			// set. Only the SlotName backstop can refuse it.
			StrayTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, new[] { Provision(DisplacedLegsSlot) });

			RegularHelmet = Item<TacticalItemDef>(false, null, new[] { HeadSlot }, new[] { Provision(HelmetMountSlot) });

			// Legs armour provides the boot mount and the left/right leg body slots.
			RegularLegs = Item<TacticalItemDef>(false, null, new[] { LegsSlot }, new[]
			{
				Provision(BootSlot), Provision(LeftLegSlot), Provision(RightLegSlot)
			});

			MutationTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, null);
			MutationTorso.IsPermanentAugment = true;
			Tag(MutationTorso, MutationTag);

			LegsMutation = Item<TacticalItemDef>(false, null, new[] { LegsSlot }, null);
			LegsMutation.IsPermanentAugment = true;
			Tag(LegsMutation, MutationTag);

			BionicTorso = Item<TacticalItemDef>(false, null, new[] { TorsoSlot }, new[] { Provision(BionicMountSlot) });
			BionicTorso.IsPermanentAugment = true;
			Tag(BionicTorso, BionicTag);

			Vest = Item<TacticalItemDef>(true, FilterTag, new[] { VestSlot }, null);
			Launcher = Item<TacticalItemDef>(true, FilterTag, new[] { LauncherSlot }, null);
			Backpack = Item<TacticalItemDef>(true, FilterTag, new[] { BackPackSlot }, null);
			Helmet = Item<TacticalItemDef>(true, FilterTag, new[] { HeadSlot }, null);
			PlainMount = Item<TacticalItemDef>(true, null, new[] { VestSlot }, null);
			WeaponSlotItem = Item<WeaponDef>(true, FilterTag, new[] { WeaponSlot }, null);
			VehicleWeapon = Item<GroundVehicleWeaponDef>(true, FilterTag, new[] { VestSlot }, null);

			All.AddRange(new TacticalItemDef[]
			{
				RegularTorso, StrayTorso, RegularHelmet, RegularLegs, MutationTorso, LegsMutation,
				BionicTorso, Vest, Launcher, Backpack, Helmet, PlainMount, WeaponSlotItem, VehicleWeapon
			});
		}

		private static ItemSlotDef Slot(string slotName, DamageHandler handler)
		{
			ItemSlotDef slot = New<ItemSlotDef>();
			slot.SlotName = slotName;
			slot.DamageHandler = handler;
			return slot;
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
