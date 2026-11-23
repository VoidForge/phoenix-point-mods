using System;
using Base.Core;
using Base.Defs;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.Entities.Addons;
using PhoenixPoint.Common.Entities.GameTags;
using PhoenixPoint.Common.Entities.GameTagsSharedData;
using PhoenixPoint.Tactical.Entities.Equipments;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Resolves the human body slots, then runs the two def sweeps in
    /// <see cref="MountRules"/>. Runs from every level setup pass, so a sweep
    /// that already applied is a no-op on the next pass.
    /// </summary>
    internal static class MountRestriction
    {
        private const string HeadSlotName = "Human_Head_SlotDef";

        private const string TorsoSlotName = "Human_Torso_SlotDef";

        private const string LegsSlotName = "Human_Legs_SlotDef";

        internal static void Apply(DefRepository repo)
        {
            if (ReferenceEquals(repo, null))
            {
                return;
            }

            AddonSlotDef head;
            AddonSlotDef torso;
            AddonSlotDef legs;
            GameTagDef mutationTag;

            ResolveFromSharedData(out head, out torso, out legs, out mutationTag);

            if (ReferenceEquals(head, null) && ReferenceEquals(torso, null) && ReferenceEquals(legs, null))
            {
                ResolveByDefName(repo, out head, out torso, out legs);
            }

            if (ReferenceEquals(head, null) && ReferenceEquals(torso, null) && ReferenceEquals(legs, null))
            {
                Log.Info("Human head, torso and legs slots were not found, so mount compatibility is unchanged.");
                return;
            }

            MountRules rules = new MountRules(repo.GetAllDefs<TacticalItemDef>(), head, torso, legs);

            int slotsAdded = rules.CompleteMutationSlots(mutationTag);
            if (slotsAdded > 0)
            {
                Log.Info(string.Format(
                    "Gave mutation body parts {0} mount slot(s) that regular armour in the same body slot provides.",
                    slotsAdded));
            }

            int filtersCleared = rules.ClearMountFilters();
            if (filtersCleared > 0)
            {
                Log.Info(string.Format(
                    "Cleared {0} mount tag requirement(s) on infantry equipment.",
                    filtersCleared));
            }
        }

        private static void ResolveFromSharedData(out AddonSlotDef head, out AddonSlotDef torso, out AddonSlotDef legs, out GameTagDef mutationTag)
        {
            head = null;
            torso = null;
            legs = null;
            mutationTag = null;

            SharedData shared = GameUtl.GameComponent<SharedData>();
            if (ReferenceEquals(shared, null) || ReferenceEquals(shared.SharedGameTags, null))
            {
                return;
            }

            HumanBodypartsItemSlots slots = shared.SharedGameTags.HumanBodyPartsSlots;
            head = slots.HeadSlotDef;
            torso = slots.TorsoSlotDef;
            legs = slots.LegsSlotDef;
            mutationTag = shared.SharedGameTags.AnuMutationTag;
        }

        // SharedData is normally present by the time a level applies def patches.
        // The names are the vanilla def names, used only if it is not.
        private static void ResolveByDefName(DefRepository repo, out AddonSlotDef head, out AddonSlotDef torso, out AddonSlotDef legs)
        {
            head = null;
            torso = null;
            legs = null;

            foreach (AddonSlotDef slot in repo.GetAllDefs<AddonSlotDef>())
            {
                if (ReferenceEquals(slot, null))
                {
                    continue;
                }

                string name;
                try
                {
                    name = slot.name;
                }
                catch (Exception)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                if (ReferenceEquals(head, null) && string.Equals(name, HeadSlotName, StringComparison.OrdinalIgnoreCase))
                {
                    head = slot;
                }
                else if (ReferenceEquals(torso, null) && string.Equals(name, TorsoSlotName, StringComparison.OrdinalIgnoreCase))
                {
                    torso = slot;
                }
                else if (ReferenceEquals(legs, null) && string.Equals(name, LegsSlotName, StringComparison.OrdinalIgnoreCase))
                {
                    legs = slot;
                }
            }
        }
    }
}
