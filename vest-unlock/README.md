# TFTV Vests Unlocked

A small Phoenix Point mod that removes TFTV's mount requirements from infantry
equipment, so vests, boots, helmet modules, rocket launcher packs and tech arms
fit any infantry body part, including bionic torsos and mutations. Mutation body
parts also receive the mount slots that regular armour in the same body slot
provides, so a vest or another mount has a slot to attach to.

Ground vehicle equipment keeps its limits.

## Why this mod exists

TFTV 1.1.4.7 (`TFTV.dll`,
`PRMBetterClasses.TFTVVests+Defs.MakeVestsOnlyForOrganicMeatbags`) creates two
game tags and uses them as mount requirements:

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
has a `GameTagFilter`, the parent must carry that tag. `UIInventorySlot`,
`AddonSlotImpl.CanAttachDirectly` and `CommonCharacterUtils.CanSwapItem` all end
in that method, so those two pieces are the only data that restricts an infantry
mount.

The mod changes that data on the defs, not the code:

1. **Mount filters.** For every `TacticalItemDef` that is not
   `IVehicleEquipment`, each `RequiredSlotBind` whose `GameTagFilter` is set and
   whose `RequiredSlot` is provided by a human body part gets `GameTagFilter =
   null`. A human body part is an item that requires the head, torso or legs slot
   from `SharedData.SharedGameTags.HumanBodyPartsSlots`; the slots those items
   provide are the infantry mount slots (the vest slot, the boot slot, the helmet
   module slot, the launcher slot and so on).
2. **Mutation mount slots.** For every body part tagged `AnuMutationTag`, each
   mount slot that a regular body part in the same body slot provides and the
   mutation does not is appended to the mutation's `ProvidedSlots`, with the same
   attachment point name. A mutation therefore mounts what the armour it replaces
   mounts. If the mutation already provides a slot, nothing is added.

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
  clearing the filter on every non-vehicle item, so the broad relaxation still
  applies when the slot data cannot be classified.
* Mutation body parts are matched by the `AnuMutationTag` tag. If
  `SharedData` is not available, the slot sweep still runs with slots matched by
  the vanilla def names (`Human_Head_SlotDef`, `Human_Torso_SlotDef`,
  `Human_Legs_SlotDef`), but the mutation sweep is skipped because the tag cannot
  be found.
* Vehicle mounts keep their filter tags. Their per-vehicle limit is the slot each
  vehicle chassis provides, which the mod does not touch.
* The mod does not patch code, does not reference `TFTV.dll` at compile time or
  run time, and does not touch armour values, weapon stats or vehicle slot defs.
* Removing the mod needs a game restart. The defs are changed for the session and
  the mod reports `CanSafelyDisable = false`, as Multi-Team Missions does.
* Without TFTV the mod still clears any mount filter a def carries and still
  completes mutation mount slots. With no such def data it changes nothing.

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
on plain def objects built with `FormatterServices.GetUninitializedObject`. It
checks that a mutation torso gains the vest and launcher slots from the regular
torso, that a bionic torso and a regular torso are left alone, that clearing is
idempotent, that filtered vest and launcher defs lose their filters, that a
ground vehicle weapon keeps its filter, and that an item whose slot no human body
part provides keeps its filter.

The harness cannot load a level: `DefRepository` is a MonoBehaviour and the game
defs are Unity assets. It also cannot call the engine's `IsCompatibleWith` on
these objects, because that method starts with a Unity `== null` check that is
true for a def object with no native side. The harness therefore checks the two
engine conditions directly: the filter is gone and the slot is provided.

## Verification

* The TFTV behaviour above was read from `TFTV.dll` 1.1.4.7:
  `MakeVestsOnlyForOrganicMeatbags` adds the tags and sets the filters as
  described, `TFTVCommonMethods.CreateNewTag` builds the tag names.
* The engine check was read from `Assembly-CSharp.dll`:
  `AddonDef.RequiredSlotBind.IsCompatibleWith` reads `GameTagFilter`;
  `AddonSlotImpl.CanAttachDirectly`, `UIInventorySlot.IsCompatibleWithItem` and
  `CommonCharacterUtils.CanSwapItem` end in it.
* `tests\run-harness.ps1` passes against the installed game.
* The built assembly was decompiled to confirm that the filter sweep writes
  `RequiredSlotBinds[j].GameTagFilter = null` through the def array and that the
  vehicle guard is an `isinst IVehicleEquipment` test.
* Not verified in this environment: a live equip on a mutated soldier, a launcher
  pack on a non-heavy torso, and a vehicle mount on another vehicle. Phoenix Point
  was not launched here.

## Changelog

### 1.1.0

* Mount requirements are now removed from every infantry mount, not only the six
  vests: boots, helmet modules, rocket launcher packs, tech arms and any other
  filtered infantry equipment.
* Mutation body parts receive the mount slots that regular armour in the same body
  slot provides, so vests and other mounts can attach to them.
* Ground vehicle equipment keeps its filters and slots.
