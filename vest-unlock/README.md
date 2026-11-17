# TFTV Vests Unlocked

A small Phoenix Point mod that removes TFTV's organic-torso rule for vests, so a
soldier with a bionic torso (the augmented chest) can wear a Hazmat Vest again,
along with the Ablative, blast, fire, poison and Nanotech vests.

## Why this mod exists

TFTV 1.1.4.7 (`TFTV.dll`,
`PRMBetterClasses.TFTVVests+Defs.MakeVestsOnlyForOrganicMeatbags`) creates the game
tag `MeatBagTorso_GameTagDef`, adds it to every torso item whose def name starts with
`AN_`, `SY_`, `NJ_`, `NEU`, `PX_` or `IN_` and does not contain `BIO`, then sets
`RequiredSlotBinds[0].GameTagFilter` on all six vests to that tag.

Bionic torsos are named `*_BIO_Torso_*` (for example
`NJ_Exo_BIO_Torso_BodyPartDef`, `SY_Shinobi_BIO_Torso_BodyPartDef`,
`NJ_Jugg_BIO_Torso_BodyPartDef`), so they never receive the tag. The engine method
`AddonDef.RequiredSlotBind.IsCompatibleWith` rejects an attachment whose
`GameTagFilter` is not present on the parent torso. The game shows no message; the
vest simply has no compatible slot.

## What it does

The mod walks every `TacticalItemDef` and sets `GameTagFilter` to `null` on any
`RequiredSlotBind` whose tag is TFTV's `MeatBagTorso_GameTagDef` (matched by exact
name or by the fixed GUID `8D13AAD6-BA65-4907-B3C8-C977B819BF48`). That filter is the
data the engine's slot check reads, so the vest becomes compatible with any torso
that provides its slot, bionic or organic.

The mod does not patch code, does not reference `TFTV.dll` at compile time or run
time, and does not touch the separate `RocketMountTorso` filter that keeps rocket
launcher packs on Heavy torsos.

`ApplyDefRepoPatches` is the primary sweep. The game calls it during every
geoscape and tactical level setup, after all mods have been enabled, and TFTV
installs the filters once in `OnModEnabled` before any level. `OnModEnabled` and
`OnLevelStart` are extra passes for mod-enable and for any level path that skips
the def patch hook. Clearing an already-null filter is a no-op.

## Install

1. Close Phoenix Point.
2. Copy this whole folder to one of these places:
   * `<Phoenix Point install>\Mods\vest-unlock\` (create `Mods` if it does not
     exist), or
   * `%USERPROFILE%\AppData\LocalLow\Snapshot Games Inc\Phoenix Point\Steam\WorkshopTool\vest-unlock\`
     if you cannot write to the install folder.
3. Start the game and enable **TFTV Vests Unlocked** in the Mods menu.

`meta.json` and `TFTVVestsUnlocked.dll` must stay in the same folder. `src` and
`build.ps1` are not needed at runtime.

## Behaviour and limits

* The combination works for every faction's bionic torso and for all six vests.
  Bionic torsos provide the vest's required slot; the only thing that blocked the
  combination was the tag filter.
* The rule is removed for every torso that provides the slot, not only bionic ones.
  Any other torso TFTV left untagged (for example a modded torso) can wear a vest
  too.
* Removing the mod needs a game restart. The defs are changed for the session and
  the mod reports `CanSafelyDisable = false`, as Multi-Team Missions does.
* Without TFTV the mod finds no matching filter and changes nothing.
* If a future TFTV changes both the tag name and its GUID, the match stops working.
  Nothing breaks; the restriction simply comes back.
* The mod does not touch the armour values, the vest effects, or the required slot
  type. It only drops the "organic torso" tag requirement.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against
`Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll` and the
.NET Framework 4.8 reference assemblies, then writes `TFTVVestsUnlocked.dll` next
to `meta.json`. It needs no NuGet packages.

## Verification

* The TFTV behaviour above was read from `TFTV.dll` 1.1.4.7:
  `MakeVestsOnlyForOrganicMeatbags` adds the tag, skips names containing `BIO`, and
  sets the filter on the Hazmat, Ablative, Nanotech, fire, poison and blast vests.
  `TFTVCommonMethods.CreateNewTag` builds the tag name as
  `MeatBagTorso_GameTagDef`.
* The engine check was read from `Assembly-CSharp.dll`:
  `AddonDef.RequiredSlotBind.IsCompatibleWith` returns false when the parent torso
  lacks `GameTagFilter`.
* The mod compiles, and the built assembly was decompiled to confirm that the sweep
  writes through `RequiredSlotBinds[i].GameTagFilter = null` on the def array.
* An independent read-only review found no blockers. It confirmed that TFTV's
  runtime-created vest defs are registered in `DefRepository._guid2Def` and are
  therefore swept, and that `ApplyDefRepoPatches` runs during level setup before
  `OnLevelStart`.
* The one review question that could not be settled from the assemblies, whether a
  bionic torso provides the vest slot, was settled in game: it does. The tag filter
  was the only blocker.
* Not verified in this environment: a live equip. Phoenix Point was not launched
  here.
