# Mist Repeller Fix

A Phoenix Point mod that makes the Synedrion Mist Repeller clear mist around its wearer at the start of the wearer's turn, before the game applies the mist will point change, and within one frame after mist appears within the repeller's radius. The existing on-move clearing still happens.

## Symptom

A soldier wearing the Mist Repeller attachment can stand in mist and keep the mist under and around the soldier until the soldier moves. The start of the soldier's turn still applies the mist will point reduction, so the attachment does not protect the soldier while the soldier holds position. Moving clears the mist, which is why the attachment looks like it only works on movement.

## Cause

The attachment grants a passive `ApplyEffectAbility` whose effect is a `RemoveTacticalVoxelEffectDef`. TFTV's `PsychicJammer` shows both: it takes the def it calls `MistRepeller` as an `ApplyEffectAbilityDef` and creates the Aspida clone's effect as a `RemoveTacticalVoxelEffectDef`, with the same `SY_MISTREPELLER` name and description keys.

`ApplyEffectAbility` applies its effect in three cases:

* in `AbilityAdded`, when `ApplyOnMove` is set and `Active` is false, it subscribes `OnActorMovedInNewTile` to `TacticalLevel.ActorMovedInNewTileEvent`, and that handler calls `ApplyEffect(GetEffectTargets())`;
* in `StartTurn`, but only when `ApplyOnStartTurn` is set, the actor is active, the turn is playing and the ability has a valid target;
* when the player activates the ability.

The reported behaviour, mist clears on movement and not at turn start, matches a passive ability with `ApplyOnMove` set and `ApplyOnStartTurn` clear. The passive part is required for the move handler: `AbilityAdded` subscribes it only when `ApplyOnMove` is set and `Active` is false.

`TacticalActor.StartTurn` runs in this order:

```
TacticalActor.StartTurn
  RestartAbilities()            -> TacticalAbility.StartTurn on every ability
  ...
  ApplyMistEffects()            -> will point change for an actor touching mist
```

The ability's own `StartTurn` therefore already runs before `ApplyMistEffects`, but it does nothing when `ApplyOnStartTurn` is clear. A soldier that does not move keeps the mist and takes the will point change.

Source references:

* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/Abilities/ApplyEffectAbility.cs` (AbilityAdded, StartTurn, GetEffectTargets, OnActorMovedInNewTile)
* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/Abilities/ApplyEffectAbilityDef.cs` (ApplyOnMove, ApplyOnStartTurn, ApplyToAllTargets)
* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/TacticalActor.cs` (StartTurn at lines 1189 to 1214, ApplyMistEffects at 1291)
* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/Effects/RemoveTacticalVoxelEffect.cs` (voxel removal, radius, per-voxel stat modifications)
* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/TacticalActorBase.cs` (SetTransform at line 666 raises the move event)
* `decompiled_source/vanilla/PhoenixPoint/Tactical/Entities/Equipments/TacticalItem.cs` (item abilities are added with the item as their source, line 799)
* `decompiled_source/mods/TFTV/TFTVVehicleRework/Aspida/PsychicJammer.cs` (the def type and effect type TFTV uses for its repeller clone)

## What this mod does

The mod uses three entry points: a Harmony prefix on `TacticalActor.StartTurn`, a Harmony finalizer on `TacticalVoxelMatrix.VoxelSpawned`, and a `LateUpdate` watcher component. The prefix runs before the original body, so it runs before `RestartAbilities` and before `ApplyMistEffects`.

For the actor whose turn is starting, the prefix looks at every `TacticalAbility` on the actor and keeps the `ApplyEffectAbility` instances that meet all of these conditions:

* the ability belongs to the Mist Repeller: it was granted by a `TacticalItem` whose def name contains `MistRepeller`, or the ability or its effect is named with `MistRepeller`;
* `Active` is false, so the ability is passive and not a player-triggered action;
* `EffectDef` is a `RemoveTacticalVoxelEffectDef`;
* `VoxelsToRemove` has the `Mist` flag.

The item check is what ties the fix to the attachment the player is wearing, whatever ability def the item grants. The name check covers the vanilla def and TFTV's `AspidaMistRepeller_AbilityDef` clone. An unrelated passive mist-removal ability, such as a personal perk granted by the actor rather than by the attachment, is left alone.

If a matching ability has `ApplyOnStartTurn` set, the mod leaves it to the game when the game's own guard would apply it: the actor is active, the turn is playing and the ability has a valid target. If that guard would skip the ability and the level is not restoring a save, the mod applies it instead. On the level's first turn this covers the Aspida clone. On the loaded turn the saved-game guard below returns first, so neither the mod nor the game applies it and the next turn does.

For each matching ability it applies the effect once, with the same effect targets that the move path uses: the actor itself for a passive `ApplyOnMove` ability that does not target all targets, otherwise the ability's own `GetTargets`. It calls `Effect.Apply` with the ability's repository and the actor as the source, so application conditions on the effect def (including conditions another mod sets) behave as they do on a move.

The prefix returns nothing and never skips the original method. It changes no defs and no fields outside its own log set. The effect def runs as authored: its application conditions and any `ActorStatModificationPerVoxel` modifications apply at turn start exactly as they do on a move.

### Immediate clearing

`TacticalVoxelMatrix.VoxelSpawned` is the game's callback for a non-empty voxel spawning, and `TacticalVoxel.SetVoxelType` calls it when a voxel becomes mist. The finalizer records the world position of each mist voxel in a per-frame bounds tied to that voxel matrix. It skips the mist that a saved game restores while `IsLoadingSavedGame` is true.

A `LateUpdate` watcher then runs one pass over the active actors. For each matching repeller ability it builds a bounds from the actor's position and the effect's `RemoveTacticalVoxelEffectDef.Radius`. If that aura bounds intersects the frame's spawn bounds, the watcher applies the effect once. The effect itself still does the exact radius, line-of-sight and application-condition checks. A bomb that spawns hundreds of voxels therefore causes one pass over the actors and at most one application per repeller, not one per voxel.

The sweep uses the same ability filter and guards as the start-turn path, except that it applies `ApplyOnStartTurn` abilities in the spawn frame instead of leaving them to the game. If the game applies one of those abilities later in the same turn, the second application finds no mist and returns before touching stats. The sweep does not run while a saved game is loading.

The finalizer only records a position; it never applies an effect. The watcher applies at most one removal per matching ability per frame that spawned mist.

Guards:

* dead actors and actors that are not in play are skipped;
* a tactical level that is loading a saved game is skipped, so a load does not apply the effect to state the save was written with;
* the start-turn path applies each ability at most once per `StartTurn`; the immediate sweep applies each ability at most once per spawning frame.

## Movement

The mod does not add a second movement hook. The game's movement code calls `SetPosition` (defined on `ActorComponent`) or `SetTransform` (overridden on `TacticalActorBase`) for navigation, exiting a vehicle, falling without support, a ram and mounted movement. `TacticalActorBase.SetTransform` raises `TacticalLevel.ActorMovedInNewTileEvent` when the actor enters a different tile. `ApplyEffectAbility` handles that event for its `ApplyOnMove` abilities.

A second hook on `SetTransform` would apply the effect twice on each tile change and would also fire on every transform update while the actor is walking. Hooking the level event again would double-apply it. The mod therefore leaves movement to the game and adds the start-of-turn and immediate-spawn cases.

The game raises the event only when the containing tile changes. A reposition inside one tile does not re-run the move handler, and this mod does not change that. An ability that has `ApplyOnMove` clear still will not fire on movement; this mod makes repeller abilities fire at turn start and when mist spawns in their radius.

## TFTV compatibility

TFTV is installed as a Workshop mod, so the mod was built around its mist and turn-start code. The mod uses no def GUID and changes no defs. It matches the attachment item and the `MistRepeller` name, plus the effect type and the mist flag.

* TFTV's Aspida vehicle module has its own repeller clone, `AspidaMistRepeller_AbilityDef`, made in `TFTVVehicleRework/Aspida/PsychicJammer.cs`. The clone has `ApplyOnStartTurn` set. The mod leaves it to the game when the game will apply it, and applies it only if the game's own guard would skip it. On the level's first turn the game's `TurnIsPlaying` check can be false, so the mod applies the clone instead. On the first turn after loading a save, the saved-game guard skips the mod and the game's own check skips the clone, so neither applies it and the next turn does. The start-turn path and the game are mutually exclusive per ability. The immediate path can also apply an `ApplyOnStartTurn` clone before the game's `StartTurn`; the later application finds no mist and returns before touching stats.
* TFTV prefixes `TacticalActor.ApplyMistEffects` to skip the will point change on turn 1 (`TFTVVanillaFixes/Tactical/WPtoMistLossTacticalVanillaFixes.cs`). TFTV's Anu blimp module adds another prefix on the same method (`AircraftReworkTacticalModules.AnuMistModule`). When the Anu blimp module is present and the actor has an Anu mutation it returns false and replaces the vanilla mist effect; it adds will points only when the actor touches mist and symbiosis is level 2. This mod never patches `ApplyMistEffects`, so both TFTV prefixes keep the final say. The harness applies TFTV's skip-first-turn prefix and checks that the mod has no patch on that method; the Anu prefix is checked in source.
* TFTV has two postfixes on `TacticalActor.StartTurn`: suppression (`TFTVSuppression.cs`) and the SnapBrace audit (`TFTVDrills/DrillsHarmony.cs`). This mod adds a prefix, so both TFTV postfixes still run after the original body. The harness applies both TFTV patch classes and shows the prefix and both postfixes on the same method.
* TFTV's aircraft rework mist repeller (`AircraftReworkTacticalModules.MistRepeller`) patches `TacticalVoxelMatrix.StartTurn` and removes half of the mist on every turn start of the level's first faction. That runs from `TacticalFaction.PlayTurnCrt` before any actor's `StartTurn`, so this mod runs after it and does not interfere. This patch is checked in source; the harness does not apply it.
* A soldier that carries both the Mist Repeller and the Anu mutation will not get the Anu mist benefit, because the mist is removed within a frame or at turn start before TFTV's `ApplyMistEffects` prefix reads it. The same happens today when the soldier moves. This is a consequence of the requested change, not a patch conflict.
* TFTV's `PsychicJammer.Change` sets an application condition on the vanilla repeller effect def when the vehicle rework loads. This mod applies the effect through `Effect.Apply`, which evaluates those conditions, so a condition that blocks the move path also blocks the start-of-turn and immediate paths. The mod does not add or remove conditions.
* TFTV's fire quencher converts Fire to Empty to Mist (`TFTVVoxels.cs`, `SetVoxelType(TacticalVoxelType.Mist, 2f, 10f)`) and does not call `UpdateVoxelMatrix`. The new finalizer still sees it because it hooks the voxel spawn callback. TFTV's other scripted mist spawns are caught in the same way when they use `SetVoxelType`.
* TFTV also patches `TacticalVoxelMatrix.VoxelSpawned`, with a prefix and a postfix (`TFTVVoxels.TacticalVoxelMatrix_VoxelSpawned_patch`). The mod's record is a finalizer, so it runs after TFTV's patches even when TFTV's postfix throws, and it does not depend on the order of the two postfixes. The harness applies TFTV's patch and shows the TFTV prefix, the TFTV postfix and the mod finalizer on the same method. The watcher is a component on the mod object. No TFTV code or def is modified.

Other mods that grant a passive mist-removing `ApplyEffectAbility` from an item named with `MistRepeller`, or name the ability or effect with `MistRepeller`, are covered without configuration. A mod that uses a different item and ability name is not.

## Install

1. Close Phoenix Point.
2. Copy the whole `mist-repeller-fix` folder into `<Phoenix Point install>\Mods\`. At minimum the folder needs `meta.json` and `MistRepellerFix.dll`; the loader ignores `src`, `tests`, `README.md` and `build.ps1`.
3. Start the game and enable **Mist Repeller Fix** in the Mods menu.
4. Load a tactical save. A soldier wearing the Mist Repeller should clear the mist around themselves when the soldier's turn starts, before the will point change applies, and within a frame after a mist weapon or reaction puts mist in the repeller's radius.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against `Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll` and `ModSDK\0Harmony.dll`.

## Verification

* The mod builds with Roslyn 10.0.302 from .NET SDK 10.0.302 against the installed game 1.30.3 assemblies.
* The built assembly was decompiled and checked: the prefix attribute is on `TacticalActor.StartTurn`, the finalizer attribute is on `TacticalVoxelMatrix.VoxelSpawned`, the watcher is a `MonoBehaviour` with a `LateUpdate`, `RemovesMist` tests `VoxelsToRemove & 1` for `TacticalVoxelType.Mist`, the ability is skipped when `Active` is set or when `ApplyOnStartTurn` is set and the game's guard passes, and the effect is applied through `Effect.Apply` with the actor as the source.
* `tests/patch-harness/run-harness.ps1` loads the built DLL and the real `Assembly-CSharp.dll` in a plain .NET Framework process and checks:
  * the prefix is attached to `TacticalActor.StartTurn` and the finalizer is attached to `TacticalVoxelMatrix.VoxelSpawned`;
  * the watcher class is a `MonoBehaviour`;
  * every game member the mod calls exists: `ApplyEffectAbility.ApplyEffectAbilityDef`, `TacticalActorBase`, `Repo`, `Source`, `HasValidTargets`, `GetTargets`, `TacticalAbilityTarget.ToEffectTarget`, `TacUtil.GetActorEffectTarget`, `Effect.Apply`, `TacticalItem.TacticalItemDef`, `TacticalItemDef.name`, `RemoveTacticalVoxelEffectDef.VoxelsToRemove`, `RemoveTacticalVoxelEffectDef.Radius`, `TacticalVoxelType.Mist`, `TacticalVoxelMatrix.VoxelSpawned`, `TacticalVoxelMatrix.TacticalLevel`, `TacticalVoxel.GetVoxelType`, `TacticalVoxel.Position`, `TacticalVoxel.Matrix`, `TacticalActorBase.InPlay`, `IsActive`, `IsDead`, `TacticalLevel`, `Pos`, `TacticalLevelController.IsLoadingSavedGame`, `TurnIsPlaying`, `Map`, `TacticalMap.GetActors<T>`, `MistRepellerWatcher.LateUpdate`, and the def fields `ApplyOnMove`, `ApplyOnStartTurn`, `ApplyToAllTargets`, `Active`;
  * the game's `ApplyEffectAbility.OnActorMovedInNewTile` and `TacticalActorBase.SetTransform` still exist, which is the movement path the README relies on;
  * when TFTV.dll is present, TFTV's two `StartTurn` postfixes, its skip-first-turn `ApplyMistEffects` prefix and its `TacticalVoxelMatrix.VoxelSpawned` prefix/postfix apply on top of this mod, and this mod has no patch on `ApplyMistEffects`. TFTV's `TacticalVoxelMatrix.StartTurn` patch and the Anu blimp `ApplyMistEffects` prefix are checked in source, not applied by the harness.
* Not verified in this environment: a live mission. Phoenix Point was not launched with the mod installed here, so the mist clearing, the immediate sweep and the will point ordering were checked against the decompiled source, the decompiled built assembly and the patch harness, not observed in play. The harness checks patch application and member names; it does not execute the sweep.

## Limits

* The mod finds the repeller by the granting item name, the ability name or the effect name, plus the effect type and voxel flag. If a future game or mod version renames all three so none contains `MistRepeller`, the mod will not find it and will log nothing.
* The mod relies on the repeller ability being passive. If a game or mod version marks it `Active`, the move handler would not run either; in that case this mod also skips it.
* Start-of-turn removal runs for every actor whose turn starts, including AI actors. Only actors that carry a matching passive ability are affected.
* The start-turn path applies at most one removal per matching ability per `StartTurn`. The immediate path applies at most one per matching ability per spawning frame. The mod does not remove mist on `ForceRestartTurn`, because that method does not call `TacticalActor.StartTurn`.
* The mod reports `CanSafelyDisable = false`. Harmony can remove the patch with `UnpatchAll`, but the mod does not unpatch on disable, so a restart is needed.
* The saved-game guard means the mod does nothing while `TacticalLevelController.IsLoadingSavedGame` is true. The next normal turn start applies the removal. The guard reads `IsFromSaveGame && !TurnIsPlaying`, so it depends on the level's turn coroutine not yet running while a save is restored.
* The prefix also runs when the game calls `TacticalActor.StartTurn` outside a normal turn start, such as the `spawn_actor` console command or a mind-control restart. The effect is a no-op when no mist is in range.
* The immediate sweep runs once per frame that spawned mist, not once per voxel. A mod that spawns mist every frame will cause a sweep every frame. The cost is one pass over the actors plus one effect application per matching carrier, not per voxel.
* The immediate sweep uses a bounding-box broad phase. A spawn in the box corner but outside the effect's exact radius can still trigger an application that removes pre-existing mist inside the effect's exact radius. The broad phase does not limit the effect to the newly spawned voxels.
* The sweep runs in `LateUpdate`, so the mist can be visible for one frame before it clears.
* A mist voxel spawned with a visual delay can leave a pending blob activation when it is removed in the sweep. Vanilla move removal has the same possible visual edge.
* The effect def runs as authored. If it has `ActorStatModificationPerVoxel`, mist that keeps spawning in the aura can add that modification once per sweep frame. The Mist Repeller's own def values are asset data; the mod does not strip them.
* The range aura clears mist around the carrier even when the carrier is not standing in it. That removes mist that could conceal the carrier or hide a scripted object. This is the range behaviour the mod was asked to add.
* The sweep only sees mist created through `TacticalVoxel.SetVoxelType`. A mod that writes the voxel type directly without that method is not covered.
* The immediate removal, like the vanilla move removal, does not call `UpdateVoxelMatrix`. The individual voxel visuals are disabled, and the matrix entities and mist front rebuild on the next update.
* A recorded spawn bounds is tied to its `TacticalVoxelMatrix`. If two tactical matrices record mist in the same frame, the bounds from the first matrix is replaced by the second. This only matters if two tactical levels spawn mist in the same frame.
* The finalizer records restored mist only outside a save load. If a save is restored while `IsLoadingSavedGame` is true, the record is skipped and the next turn handles any remaining mist.