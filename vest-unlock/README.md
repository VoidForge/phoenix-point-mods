# TFTV Vests Unlocked

A small Phoenix Point mod that removes TFTV's mount requirements from infantry
equipment, so vests, boots, helmet modules, rocket launcher packs and tech arms
fit any infantry body part, including bionic torsos and mutations. Mutation body
parts also receive the mount slots that regular armour in the same body slot
provides, so a vest or another mount has a slot to attach to.

Ground vehicle equipment keeps its limits.

## Why this mod exists

TFTV 1.1.4.7 (`TFTV.dll`,
`TFTV.TFTVVests+Defs.MakeVestsOnlyForOrganicMeatbags`) creates two game tags and
uses them as mount requirements:

* `MeatBagTorso_GameTagDef` (GUID `8D13AAD6-BA65-4907-B3C8-C977B819BF48`)
  goes on every torso item whose def name contains `Torso` and starts with
  `AN_`, `SY_`, `NJ_`, `NEU`, `PX_` or `IN_`, unless the name contains
  `BIO`. The six vests then require that tag.
* `RocketMountTorso_GameTagDef` (GUID `04ABD5E5-6666-4E8E-AF19-EF958315CDE1`)
  goes on the torsos that also carry `Heavy_ClassTagDef`, unless the name starts
  with `IN_`. The four rocket launcher packs then require that tag.

Bionic torsos are named `*_BIO_*` and are skipped, so they never receive the
vest tag. Any other body part the name test misses stays untagged too: the test
looks for `Torso` in the name and a fixed prefix, not for the item being a body
part. The engine shows no message when an item has no compatible slot; it just
refuses the mount.

## What it does

The engine decides whether an attachment fits in
`AddonDef.RequiredSlotBind.IsCompatibleWith(AddonDef)`. That method checks two
pieces of def data: the parent must provide the required slot, and when the bind
has a `GameTagFilter`, the parent must carry that tag.
`AddonSlotImpl.CanAttachDirectly`, `CommonCharacterUtils.CanSwapItem` and the
slot-provider branch of `UIInventorySlot.IsCompatibleWithItem` all end in that
method, so those two pieces are the def data that gates an infantry mount. The
mod does not change the separate list filters in `UIInventorySlot` or the
permanent-augment rule in `UIInventorySlot.CanAcceptItem`.

The mod changes that data on the defs, not the code:

1. **Mount filters.** For every `TacticalItemDef` that is not
   `IVehicleEquipment`, each `RequiredSlotBind` whose `GameTagFilter` is set and
   whose `RequiredSlot` is provided by a human body part gets
   `GameTagFilter = null`. A human body part is an item that requires one of the
   nine structural human body slots, resolved from the defs by name:
   `Human_Head_SlotDef`, `Human_Torso_SlotDef`, `Human_Legs_SlotDef`,
   `Human_LeftArm_SlotDef`, `Human_RightArm_SlotDef`, `Human_LeftLeg_SlotDef`,
   `Human_RightLeg_SlotDef`, `Human_LeftHand_SlotDef`,
   `Human_RightHand_SlotDef`. The slots those items provide are the infantry
   mount slots (the vest slot, the boot slot, the helmet module slot, the launcher
   slot and so on).
2. **Mutation mount slots.** For every body part tagged `AnuMutationTag`, each
   mount slot that a regular body part in the same body slot provides and the
   mutation does not is appended to the mutation's `ProvidedSlots`, with the same
   attachment point name. A mutation therefore mounts what the armour it replaces
   mounts. Body-part slots are never copied. Three markers are checked: the nine
   resolved body slot defs, `DamageHandler.Slot` (the engine's body-part health
   marker), and the structural `SlotName` values (`Head`, `Torso`, `Legs`,
   `LeftArm`, `RightArm`, `LeftLeg`, `RightLeg`, `LeftHand`, `RightHand`,
   `Carapace`) as a backstop. `DamageHandler.Slot` alone is not enough: `Human_Legs_SlotDef`
   and the hand slots are `ParentItem`. If the mutation already provides a slot,
   nothing is added.

The mod does not read the body slots from
`SharedData.SharedGameTags.HumanBodyPartsSlots`. In the installed
`SharedGameTagsDataDef`, that struct points `LegsSlotDef` at
`Human_LegsAttachment_SlotDef`, which is the mount slot on the legs item, not
`Human_Legs_SlotDef`, the slot the legs body part requires. Resolving the slots
by def name keeps the legs body slot out of the mount set and lets a legs mutation
be recognised as a body part. The mutation tag still comes from `SharedData`.

Ground vehicle equipment is skipped. `GroundVehicleWeaponDef` and
`GroundVehicleModuleDef` implement `IVehicleEquipment`, and each vehicle chassis
provides its own slots, so a vehicle mount already fits only that vehicle. The mod
leaves those filters and slots alone.

The sweeps are idempotent. `ApplyDefRepoPatches` is the primary hook: the game
calls it during every geoscape and tactical level setup, after all mods have been
enabled, and TFTV installs the filters once in `OnModEnabled` before any level.
`OnModEnabled` covers the case where the repository is already available when the
mod is switched on, and `OnLevelStart` is a later fallback in case a level setup
path skips the def patch hook.

## Install

1. Close Phoenix Point.
2. Copy this whole folder to one of these places:
   * `<Phoenix Point install>\Mods\vest-unlock\` (create `Mods` if it does not
     exist), or
   * `%USERPROFILE%\AppData\LocalLow\Snapshot Games Inc\Phoenix Point\Steam\WorkshopTool\vest-unlock\`
     if you cannot write to the install folder.
3. Start the game and enable **TFTV Vests Unlocked** in the Mods menu.

`meta.json` and `TFTVVestsUnlocked.dll` must stay in the same folder. `src`,
`tests` and `build.ps1` are not needed at runtime.

## Behaviour and limits

* Every non-vehicle mount whose required slot is provided by a human body part
  loses its tag filter. That covers TFTV's vests, the four launcher packs and any
  other mod's infantry equipment that uses the same field. A mount with no filter
  is unchanged.
* A body part that provides a mount slot accepts every mount for that slot,
  whichever faction, class or body type the item was written for. The slot rules
  still apply: a strong addon slot holds one strong addon, and a weak addon that
  is already on the slot cannot be added twice.
* If no human body part provides any slot, the filter sweep falls back to
  clearing the filter on every non-vehicle item whose required slot is not a
  body-part slot, so the broad relaxation still applies when the slot data cannot
  be classified.
* The nine body slots are resolved by def name at every level setup. If some are
  missing, the log reports how many were found and the body parts behind the
  missing names are not classified: their mount slots stay out of the filter
  sweep and mutations in those slots receive nothing. If none are found, the mod
  leaves the defs unchanged.
* Mutation body parts are matched by the `AnuMutationTag` tag from `SharedData`.
  If that tag is unavailable, the filter sweep still runs but the mutation sweep
  is skipped.
* Body-part slots are never added to a mutation, so the head, arm and leg body
  parts keep attaching to the chassis in their own slots. The structural
  `SlotName` backstop would also treat a modded mount that reuses one of those
  names as a body slot, and a modded mount marked `DamageHandler.Slot` is
  treated as a body slot for the same reason.
* Vehicle mounts keep their filter tags. Their per-vehicle limit is the slot each
  vehicle chassis provides, which the mod does not touch.
* The mod does not patch code, does not reference `TFTV.dll` at compile time or
  run time, and does not touch armour values, weapon stats or vehicle slot defs.
* Removing the mod needs a game restart. The defs are changed for the session and
  the mod reports `CanSafelyDisable = false`, as Multi-Team Missions does.
* Without TFTV the mod still clears any mount filter whose required slot is a
  recognized human mount slot and still completes mutation mount slots. With no
  such def data it changes nothing.
* Updating the mod in a running session does not remove a slot an earlier version
  already appended to a mutation def. Restart the game after replacing the files.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against
`Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll` and the
.NET Framework 4.8 reference assemblies, then writes `TFTVVestsUnlocked.dll` next
to `meta.json`. It needs no NuGet packages.

## Tests

```powershell
pwsh -File tests\run-harness.ps1
pwsh -File tests\run-harness.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The harness loads the built mod and the game assemblies, then drives both sweeps
on plain def objects built with `FormatterServices.GetUninitializedObject`. The
fixture uses the installed slot data: head, torso and both arm slots are
`DamageHandler.Slot` health slots, `Legs` is `ParentItem`, and the mount slots
use `BackPack`, `HeadAttachment`, `LegsAttachment` and similar names.

It checks that a torso mutation gains the vest, launcher and backpack mount slots
from the regular torso but not the head, leg or arm body slots; that a body slot
shaped like the real legs slot but missing from the resolved list is also refused;
that a legs mutation gains the boot slot without the left or right leg body slots;
that a bionic torso with its own mount is not used as a donor; that the declared
body-slot name list matches the nine installed names and excludes
`Human_LegsAttachment_SlotDef`; that filtered vest, launcher and backpack defs
lose their filters while a body-part item, a non-mount item and a ground vehicle
weapon keep theirs; and that both sweeps are idempotent.

The harness cannot load a level: `DefRepository` is a MonoBehaviour and the game
defs are Unity assets. It also cannot call the engine's `IsCompatibleWith` on
these objects, because that method starts with a Unity `== null` check that is
true for a def object with no native side. The harness therefore checks the two
engine conditions directly: the filter is gone and the slot is provided.

Three scratch negative builds check that the fixture can fail: removing the
`SlotName` backstop makes the displaced-legs check fail, removing
`Human_Legs_SlotDef` from the declared body-slot names fails the name checks,
and removing the permanent-augment donor filter fails the bionic donor check.

The harness calls `MountRules` directly with a hand-built nine-slot list. It does
not exercise `MountRestriction.ResolveBodySlots`, which needs a real
`DefRepository`; the nine-name constant is checked by reflection instead.

## Verification

* The TFTV behaviour above was read from `TFTV.dll` 1.1.4.7:
  `TFTV.TFTVVests+Defs.MakeVestsOnlyForOrganicMeatbags` adds the tags and sets
  the filters as described, `TFTVCommonMethods.CreateNewTag` builds the tag names.
* The engine check was read from `Assembly-CSharp.dll`:
  `AddonDef.RequiredSlotBind.IsCompatibleWith` reads `GameTagFilter`;
  `AddonSlotImpl.CanAttachDirectly`, the slot-provider branch of
  `UIInventorySlot.IsCompatibleWithItem` and `CommonCharacterUtils.CanSwapItem`
  end in it.
* The slot values were read from `sharedassets0.assets`:
  `SharedGameTagsDataDef` points `HumanBodyPartsSlots.LegsSlotDef` at
  `Human_LegsAttachment_SlotDef`; `Human_Legs_SlotDef` is `ParentItem` with
  `SlotName` `Legs`; the head, torso and arm slots are `Slot`; the hand slots
  and `Human_Hair_SlotDef`/`Human_FacialHair_SlotDef` are `ParentItem`;
  `Human_HeadAttachment_SlotDef`, `Human_BackPack_SlotDef`,
  `Human_Holster_SlotDef`, `Human_ShieldPoint_Back_SlotDef` and
  `Human_MechArm_SlotDef` are `AttachedItem`.
* The real vest and launcher items use `Human_BackPack_SlotDef`
  (`AttachedItem`), and the Technician mech arms use `Human_MechArm_SlotDef`
  (`AttachedItem`), so the body-slot exclusions cannot skip them.
* `tests\run-harness.ps1` passes against the installed game.
* The built assembly was decompiled to confirm that the filter sweep writes
  `RequiredSlotBinds[j].GameTagFilter = null` through the def array, that the
  vehicle guard is an `isinst IVehicleEquipment` test, and that slot copying
  goes through `IsBodySlot`.
* The 1.1.0 deployment log showed the slot copy adding `Human_Head_SlotDef`,
  `Human_LeftArm_SlotDef`, `Human_RightArm_SlotDef` and `Human_Legs_SlotDef` to
  torso mutations. 1.1.1 excluded `DamageHandler.Slot` and the resolved body
  slots, but the resolved legs slot was `Human_LegsAttachment_SlotDef`, so the
  legs slot was still copied and legs mutations were not recognised. 1.1.2
  resolves the nine body slots by def name; 1.1.3 keeps that resolution, adds
  `Carapace` to the backstop and makes the bionic donor check real.
* Not verified in this environment: a live equip on a mutated soldier after the
  1.1.3 fix, a launcher pack on a non-heavy torso, and a vehicle mount on another
  vehicle. Phoenix Point was not launched here.
* `MountRestriction.ResolveBodySlots` is not exercised by the harness; the
  nine-name constant and the `MountRules` behavior around it are.

## Changelog

### 1.1.3

* Added `Carapace` to the structural `SlotName` backstop. No human carapace slot
  exists in the installed data, so this only covers a modded one.
* The bionic torso in the harness now provides its own mount slot, so the
  permanent-augment donor exclusion is tested instead of passing on an empty
  fixture.
* The harness compares the nine body-slot names one by one and drops fixture
  tautologies. Three scratch negative builds confirm the guards are tested.
* README corrections: the partial-resolution behavior, the filter scope without
  TFTV, the resolver not being exercised by the harness, and the
  `DamageHandler.Slot` backstop case.

### 1.1.2

* Fix: body slots are now resolved by def name from the nine structural human
  slots. The previous code took the legs slot from
  `SharedData.SharedGameTags.HumanBodyPartsSlots.LegsSlotDef`, which is
  `Human_LegsAttachment_SlotDef` (a mount), not `Human_Legs_SlotDef`. As a
  result 1.1.1 still copied `Human_Legs_SlotDef` to torso mutations and did not
  recognise legs mutations at all.
* Added the structural `SlotName` backstop and the nine-name body-slot list.
* The harness now models the installed slot values, including the
  `ParentItem` legs slot, the arm and hand slots, a displaced legs slot and the
  body-slot name constants. Two scratch negative builds confirm the checks fail
  when the guards are removed.
* Corrected the TFTV namespace and the README claims about the engine gate, the
  empty-slot fallback, the copied slot kinds and the health-slot marker.

### 1.1.1

* Incomplete fix: mutation slot completion skipped `DamageHandler.Slot` slots.
  `Human_Legs_SlotDef` is `ParentItem`, and the legs body slot was taken from
  the wrong `SharedData` field, so the legs slot was still copied. 1.1.2
  replaces the resolution.

### 1.1.0

* Mount requirements are now removed from every infantry mount, not only the six
  vests: boots, helmet modules, rocket launcher packs, tech arms and any other
  filtered infantry equipment.
* Mutation body parts receive the mount slots that regular armour in the same body
  slot provides, so vests and other mounts can attach to them.
* Ground vehicle equipment keeps its filters and slots.
