using System;
using Base.Defs;
using PhoenixPoint.Common.Entities.GameTags;
using PhoenixPoint.Tactical.Entities.Equipments;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Clears TFTV's organic-torso tag filter from every item that carries it.
    /// TFTV creates the tag as "MeatBagTorso_GameTagDef" with a fixed GUID and
    /// installs it on the six vest attachments (blast, fire, poison, Nanotech,
    /// Hazmat, Ablative). Matching the exact name or the fixed GUID, rather than a
    /// substring, means the mod does not need TFTV.dll at compile time or at run
    /// time and cannot sweep an unrelated tag whose name happens to contain the word.
    /// </summary>
    internal static class VestRestriction
    {
        private const string TagName = "MeatBagTorso_GameTagDef";

        private const string TagGuid = "8D13AAD6-BA65-4907-B3C8-C977B819BF48";

        internal static int Remove(DefRepository repo)
        {
            if (repo == null)
            {
                return 0;
            }

            int removed = 0;
            foreach (TacticalItemDef item in repo.GetAllDefs<TacticalItemDef>())
            {
                if (item == null)
                {
                    continue;
                }

                // RequiredSlotBinds is an array field on AddonDef, so writing through
                // binds[i] changes the def itself. A foreach copy would not.
                var binds = item.RequiredSlotBinds;
                if (binds == null)
                {
                    continue;
                }

                for (int i = 0; i < binds.Length; i++)
                {
                    var filter = binds[i].GameTagFilter;
                    if (!IsVestTag(filter))
                    {
                        continue;
                    }

                    binds[i].GameTagFilter = null;
                    removed++;

                    Log.Info(string.Format(
                        "Cleared the {0} requirement on {1}.",
                        filter.name,
                        item.name));
                }
            }

            return removed;
        }

        private static bool IsVestTag(GameTagDef tag)
        {
            if (tag == null)
            {
                return false;
            }

            if (string.Equals(tag.name, TagName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // The GUID is fixed by TFTV, so the tag keeps matching even if a later
            // version renames the def. BaseDef.Guid stores the braced form.
            string guid = tag.Guid;
            return !string.IsNullOrEmpty(guid)
                && string.Equals(guid.Trim('{', '}', ' '), TagGuid, StringComparison.OrdinalIgnoreCase);
        }
    }
}
