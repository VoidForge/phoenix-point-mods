using System;
using Base.Core;
using Base.Defs;
using Base.Levels;
using PhoenixPoint.Modding;

namespace TFTVVestsUnlocked
{
    /// <summary>
    /// Entry point. The mod changes the def data that decides what can mount on
    /// what, instead of patching game or TFTV code.
    ///
    /// TFTV's TFTVVests.Defs.MakeVestsOnlyForOrganicMeatbags marks organic torsos
    /// with the tag "MeatBagTorso_GameTagDef" and makes the six vests require that
    /// tag. It picks torsos by name: the name must contain "Torso" and start with
    /// "AN_", "SY_", "NJ_", "NEU", "PX_" or "IN_". Bionic torsos are skipped by the
    /// "BIO" check and never get the tag. A body part the name test misses never
    /// gets it either. The same function also puts the
    /// "RocketMountTorso_GameTagDef" filter on the four rocket launcher packs.
    ///
    /// The engine's only mount check is AddonDef.RequiredSlotBind.IsCompatibleWith:
    /// the parent must provide the required slot and carry the filter tag.
    /// MountRules clears that tag on infantry equipment and completes the mount
    /// slots of mutation body parts. Ground vehicle equipment keeps its filters,
    /// because each vehicle provides its own slots.
    ///
    /// The sweep runs from three places. ApplyDefRepoPatches is the primary one:
    /// the game calls it during every geoscape and tactical level setup, after all
    /// mods have been enabled, and TFTV installs the filters once in OnModEnabled
    /// before any level. OnModEnabled covers the case where the repository is
    /// already available when the mod is switched on, and OnLevelStart is a later
    /// fallback in case a level setup path skips the def patch hook. Both sweeps
    /// are idempotent.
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
            TryApply(GameUtl.GameComponent<DefRepository>());
        }

        public override void ApplyDefRepoPatches(DefRepository defRepo)
        {
            TryApply(defRepo);
        }

        public override void OnLevelStart(Level level)
        {
            TryApply(GameUtl.GameComponent<DefRepository>());
        }

        private static void TryApply(DefRepository repo)
        {
            if (ReferenceEquals(repo, null))
            {
                return;
            }

            try
            {
                MountRestriction.Apply(repo);
            }
            catch (Exception ex)
            {
                Log.Error("Could not relax the mount requirements.", ex);
            }
        }
    }
}
