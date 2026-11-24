using System;
using System.Collections.Generic;
using Base.Core;
using Base.Defs;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.Entities.Addons;
using PhoenixPoint.Common.Entities.GameTags;
using PhoenixPoint.Tactical.Entities.Equipments;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Resolves the human body slots and the mutation tag, then runs the two def
    /// sweeps in <see cref="MountRules"/>. Runs from every level setup pass, so a
    /// sweep that already applied is a no-op on the next pass.
    /// </summary>
    internal static class MountRestriction
    {
        // The structural human body slots, resolved by def name.
        //
        // SharedData.SharedGameTags.HumanBodyPartsSlots is not used for these. The
        // installed SharedGameTagsDataDef points its LegsSlotDef at
        // Human_LegsAttachment_SlotDef, which is the mount slot on the legs item,
        // not Human_Legs_SlotDef, the slot the legs body part requires. Using that
        // struct left Human_Legs_SlotDef unrecognised: a torso donor's legs slot
        // was copied to torso mutations and legs mutations were not seen as body
        // parts at all.
        private static readonly string[] BodySlotNames = new string[]
        {
            "Human_Head_SlotDef",
            "Human_Torso_SlotDef",
            "Human_Legs_SlotDef",
            "Human_LeftArm_SlotDef",
            "Human_RightArm_SlotDef",
            "Human_LeftLeg_SlotDef",
            "Human_RightLeg_SlotDef",
            "Human_LeftHand_SlotDef",
            "Human_RightHand_SlotDef"
        };

        internal static void Apply(DefRepository repo)
        {
            if (ReferenceEquals(repo, null))
            {
                return;
            }

            List<AddonSlotDef> bodySlots = ResolveBodySlots(repo);
            if (bodySlots.Count == 0)
            {
                Log.Info("None of the human body slot defs were found, so mount compatibility is unchanged.");
                return;
            }

            if (bodySlots.Count < BodySlotNames.Length)
            {
                Log.Info(string.Format(
                    "Resolved {0} of {1} human body slots by def name.",
                    bodySlots.Count,
                    BodySlotNames.Length));
            }

            MountRules rules = new MountRules(repo.GetAllDefs<TacticalItemDef>(), bodySlots);

            int slotsAdded = rules.CompleteMutationSlots(ResolveMutationTag());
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

        private static List<AddonSlotDef> ResolveBodySlots(DefRepository repo)
        {
            List<AddonSlotDef> found = new List<AddonSlotDef>();
            HashSet<string> remaining = new HashSet<string>(BodySlotNames, StringComparer.OrdinalIgnoreCase);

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

                if (remaining.Remove(name))
                {
                    found.Add(slot);
                }
            }

            return found;
        }

        private static GameTagDef ResolveMutationTag()
        {
            SharedData shared = GameUtl.GameComponent<SharedData>();
            if (ReferenceEquals(shared, null) || ReferenceEquals(shared.SharedGameTags, null))
            {
                return null;
            }

            return shared.SharedGameTags.AnuMutationTag;
        }
    }
}
