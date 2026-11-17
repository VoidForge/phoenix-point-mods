using System;
using Base.Core;
using Base.Defs;
using Base.Levels;
using PhoenixPoint.Modding;
using PhoenixPoint.Tactical.Entities.Equipments;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Entry point. TFTV's TFTVVests.Defs.MakeVestsOnlyForOrganicMeatbags gives every
    /// organic torso the game tag "MeatBagTorso_GameTagDef" and then makes every vest
    /// attachment require that tag. Bionic torsos are named *BIO* and are skipped, so
    /// a vest can never find a compatible slot on them.
    ///
    /// This mod does not patch TFTV's code. It clears the GameTagFilter that carries
    /// the requirement, which is the same data the engine's slot check reads. Clearing
    /// it leaves every other part of the vest rule, including the required slot itself,
    /// untouched.
    ///
    /// The sweep runs from three places. ApplyDefRepoPatches is the primary one: the
    /// game calls it during every geoscape and tactical level setup, after all mods have
    /// been enabled, and TFTV installs the filters once in OnModEnabled before any level.
    /// OnModEnabled covers the case where the repository is already available when the
    /// mod is switched on, and OnLevelStart is a later fallback in case a level setup
    /// path skips the def patch hook. Clearing an already-null filter is a no-op.
    /// </summary>
    public sealed class VestUnlockMod : ModMain
    {
        // Def data is changed for the session and is not restored on disable, so the
        // game must not pretend this mod can be unloaded in place.
        public override bool CanSafelyDisable
        {
            get { return false; }
        }

        public override void OnModEnabled()
        {
            Log.Logger = Logger;
            TryClear(GameUtl.GameComponent<DefRepository>());
        }

        public override void ApplyDefRepoPatches(DefRepository defRepo)
        {
            TryClear(defRepo);
        }

        public override void OnLevelStart(Level level)
        {
            TryClear(GameUtl.GameComponent<DefRepository>());
        }

        private static void TryClear(DefRepository repo)
        {
            if (repo == null)
            {
                return;
            }

            try
            {
                int removed = VestRestriction.Remove(repo);
                if (removed > 0)
                {
                    Log.Info(string.Format(
                        "Removed the organic-torso requirement from {0} vest slot filter(s).",
                        removed));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not remove the organic-torso vest requirement.", ex);
            }
        }
    }
}
