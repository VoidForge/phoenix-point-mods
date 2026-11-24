using System;
using System.Collections.Generic;
using Base.Defs;
using Code.PhoenixPoint.Tactical.Entities.Equipments;
using PhoenixPoint.Common.Entities.Addons;
using PhoenixPoint.Common.Entities.GameTags;
using PhoenixPoint.Tactical.Entities.Equipments;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Changes the def data that decides what can mount on what.
    ///
    /// The engine attaches an addon only when the parent provides the child's
    /// <c>RequiredSlot</c> and the parent carries the required slot's
    /// <c>GameTagFilter</c> tag (AddonDef.RequiredSlotBind.IsCompatibleWith).
    /// The attach path checks no other def data: AddonSlotImpl.CanAttachDirectly,
    /// CommonCharacterUtils.CanSwapItem and the slot-provider branch of
    /// UIInventorySlot.IsCompatibleWithItem all end in that same method. This
    /// class therefore
    ///
    /// 1. clears <c>GameTagFilter</c> on every non-vehicle item whose required
    ///    slot is a mount slot of a human body part, so infantry equipment fits
    ///    any infantry body part, organic, bionic or mutated, and
    /// 2. gives a mutation body part the mount slots that the regular armour for
    ///    the same body slot provides, so a mount has a slot to attach to on a
    ///    mutation. Body-part slots are never copied: the resolved head, torso,
    ///    arm, leg and hand slots, the slots the engine marks with
    ///    DamageHandler.Slot for body-part health, and slots whose SlotName is a
    ///    structural body-part name are excluded. Copying one would let that body
    ///    part attach under the mutation instead of the chassis.
    ///
    /// Ground vehicle equipment (IVehicleEquipment) keeps its filters. Each
    /// ground vehicle provides its own slots, so a vehicle mount already fits
    /// only the vehicle chassis that provides its slot.
    /// </summary>
    internal sealed class MountRules
    {
        private readonly List<TacticalItemDef> _items = new List<TacticalItemDef>();
        private readonly List<TacticalItemDef> _humanBodyParts = new List<TacticalItemDef>();
        private readonly HashSet<AddonSlotDef> _mountSlots = new HashSet<AddonSlotDef>();
        private readonly List<AddonSlotDef> _bodySlots = new List<AddonSlotDef>();

        // SlotName values of the structural human body parts. Used as a backstop
        // when the resolved body-slot list misses a def, for example after a def
        // rename or when another mod replaces the slot. No mount in the installed
        // data uses one of these names.
        private static readonly HashSet<string> StructuralSlotNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Head",
            "Torso",
            "Legs",
            "LeftArm",
            "RightArm",
            "LeftLeg",
            "RightLeg",
            "LeftHand",
            "RightHand",
            "Carapace"
        };

        internal MountRules(IEnumerable<TacticalItemDef> items, IEnumerable<AddonSlotDef> bodySlots)
        {
            if (items != null)
            {
                foreach (TacticalItemDef item in items)
                {
                    if (!ReferenceEquals(item, null))
                    {
                        _items.Add(item);
                    }
                }
            }

            if (bodySlots != null)
            {
                foreach (AddonSlotDef slot in bodySlots)
                {
                    AddBodySlot(slot);
                }
            }

            // A human body part requires one of the three human body slots. The
            // slots it provides are the mount points an infantry mount can use.
            for (int i = 0; i < _items.Count; i++)
            {
                TacticalItemDef item = _items[i];
                if (!IsHumanBodyPart(item))
                {
                    continue;
                }

                _humanBodyParts.Add(item);

                AddonDef.ProvidedSlotBind[] provided = item.ProvidedSlots;
                if (provided == null)
                {
                    continue;
                }

                for (int p = 0; p < provided.Length; p++)
                {
                    AddonSlotDef providedSlot = provided[p].ProvidedSlot;
                    if (!ReferenceEquals(providedSlot, null) && !IsBodySlot(providedSlot))
                    {
                        _mountSlots.Add(providedSlot);
                    }
                }
            }
        }

        /// <summary>
        /// Clears the tag filter on every non-vehicle item that mounts on a human
        /// body slot. Returns the number of filters that were non-null.
        /// </summary>
        internal int ClearMountFilters()
        {
            int cleared = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                TacticalItemDef item = _items[i];

                // A ground vehicle mount belongs to one vehicle through the slots
                // that vehicle provides. Leave those filters alone.
                if (item is IVehicleEquipment)
                {
                    continue;
                }

                // RequiredSlotBinds is an array field, so writing through binds[b]
                // changes the def itself. A copy of the struct would not.
                AddonDef.RequiredSlotBind[] binds = item.RequiredSlotBinds;
                if (binds == null)
                {
                    continue;
                }

                for (int b = 0; b < binds.Length; b++)
                {
                    GameTagDef filter = binds[b].GameTagFilter;
                    if (ReferenceEquals(filter, null))
                    {
                        continue;
                    }

                    if (!IsMountSlot(binds[b].RequiredSlot))
                    {
                        continue;
                    }

                    binds[b].GameTagFilter = null;
                    cleared++;

                    Log.Info("Cleared the " + Describe(filter) + " requirement from " + Describe(item) + ".");
                }
            }

            return cleared;
        }

        /// <summary>
        /// Adds the mount slots that regular armour in the same body slot provides
        /// to every mutation body part that lacks them. Returns the number of
        /// provided slots that were added.
        /// </summary>
        internal int CompleteMutationSlots(GameTagDef mutationTag)
        {
            if (ReferenceEquals(mutationTag, null))
            {
                return 0;
            }

            int added = 0;
            for (int m = 0; m < _humanBodyParts.Count; m++)
            {
                TacticalItemDef mutation = _humanBodyParts[m];
                if (!HasTag(mutation, mutationTag))
                {
                    continue;
                }

                for (int s = 0; s < _bodySlots.Count; s++)
                {
                    AddonSlotDef bodySlot = _bodySlots[s];
                    if (!RequiresSlot(mutation, bodySlot))
                    {
                        continue;
                    }

                    for (int d = 0; d < _humanBodyParts.Count; d++)
                    {
                        TacticalItemDef donor = _humanBodyParts[d];
                        if (ReferenceEquals(donor, mutation))
                        {
                            continue;
                        }

                        // Regular armour only. Bionics and other mutations are not
                        // the model for what a mutated body part mounts.
                        if (donor.IsPermanentAugment)
                        {
                            continue;
                        }

                        if (HasTag(donor, mutationTag))
                        {
                            continue;
                        }

                        if (!RequiresSlot(donor, bodySlot))
                        {
                            continue;
                        }

                        added += CopyMissingSlots(donor, mutation);
                    }
                }
            }

            return added;
        }

        private int CopyMissingSlots(TacticalItemDef donor, TacticalItemDef mutation)
        {
            AddonDef.ProvidedSlotBind[] provided = donor.ProvidedSlots;
            if (provided == null)
            {
                return 0;
            }

            int added = 0;
            for (int i = 0; i < provided.Length; i++)
            {
                AddonSlotDef slot = provided[i].ProvidedSlot;
                if (ReferenceEquals(slot, null) || IsBodySlot(slot) || ProvidesSlot(mutation, slot))
                {
                    continue;
                }

                AddProvidedSlot(mutation, provided[i]);
                added++;
                Log.Info("Gave " + Describe(mutation) + " the " + Describe(slot) + " mount that " + Describe(donor) + " provides.");
            }

            return added;
        }

        private static void AddProvidedSlot(TacticalItemDef mutation, AddonDef.ProvidedSlotBind bind)
        {
            AddonDef.ProvidedSlotBind[] current = mutation.ProvidedSlots;
            AddonDef.ProvidedSlotBind[] next;

            if (current == null)
            {
                next = new AddonDef.ProvidedSlotBind[1];
            }
            else
            {
                next = new AddonDef.ProvidedSlotBind[current.Length + 1];
                Array.Copy(current, next, current.Length);
            }

            next[next.Length - 1] = bind;
            mutation.ProvidedSlots = next;
        }

        private void AddBodySlot(AddonSlotDef slot)
        {
            if (!ReferenceEquals(slot, null) && !_bodySlots.Contains(slot))
            {
                _bodySlots.Add(slot);
            }
        }

        private bool IsHumanBodyPart(TacticalItemDef item)
        {
            for (int i = 0; i < _bodySlots.Count; i++)
            {
                if (RequiresSlot(item, _bodySlots[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsMountSlot(AddonSlotDef slot)
        {
            if (ReferenceEquals(slot, null) || IsBodySlot(slot))
            {
                return false;
            }

            // With no resolved human body part the slot cannot be classified.
            // Fall back to the broad rule rather than silently doing nothing.
            return _mountSlots.Count == 0 || _mountSlots.Contains(slot);
        }

        // A body-part slot must never be treated as a mount. Three markers are
        // checked:
        // 1. the resolved human body slots; this is the authoritative set,
        // 2. DamageHandler.Slot, the engine's body-part health marker. It is not
        //    complete: Human_Legs_SlotDef and the hand slots are ParentItem,
        // 3. the structural SlotName; a backstop if the resolved set misses a def.
        private bool IsBodySlot(AddonSlotDef slot)
        {
            if (ReferenceEquals(slot, null) || _bodySlots.Contains(slot))
            {
                return true;
            }

            ItemSlotDef itemSlot = slot as ItemSlotDef;
            if (ReferenceEquals(itemSlot, null))
            {
                return false;
            }

            if (itemSlot.DamageHandler == DamageHandler.Slot)
            {
                return true;
            }

            return !string.IsNullOrEmpty(itemSlot.SlotName) && StructuralSlotNames.Contains(itemSlot.SlotName);
        }

        private static bool RequiresSlot(TacticalItemDef item, AddonSlotDef slot)
        {
            if (ReferenceEquals(slot, null))
            {
                return false;
            }

            AddonDef.RequiredSlotBind[] binds = item.RequiredSlotBinds;
            if (binds == null)
            {
                return false;
            }

            for (int i = 0; i < binds.Length; i++)
            {
                if (ReferenceEquals(binds[i].RequiredSlot, slot))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ProvidesSlot(TacticalItemDef item, AddonSlotDef slot)
        {
            AddonDef.ProvidedSlotBind[] provided = item.ProvidedSlots;
            if (provided == null)
            {
                return false;
            }

            for (int i = 0; i < provided.Length; i++)
            {
                if (ReferenceEquals(provided[i].ProvidedSlot, slot))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasTag(TacticalItemDef item, GameTagDef tag)
        {
            GameTagsList tags = item.Tags;
            return tags != null && tags.Contains(tag);
        }

        private static string Describe(BaseDef def)
        {
            if (ReferenceEquals(def, null))
            {
                return "(none)";
            }

            // Outside the game there is no Unity player behind BaseDef.name, and
            // the headless harness has no logger anyway.
            if (Log.Logger == null)
            {
                return "(unnamed)";
            }

            try
            {
                string name = def.name;
                return string.IsNullOrEmpty(name) ? "(unnamed)" : name;
            }
            catch (Exception)
            {
                return "(unnamed)";
            }
        }
    }
}
