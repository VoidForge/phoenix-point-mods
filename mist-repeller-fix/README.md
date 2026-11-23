# Mist Repeller Fix

A Phoenix Point mod that makes the Synedrion Mist Repeller clear the mist around its wearer at the start of the wearer's turn, before the game applies the mist will point change. The existing on-move clearing still happens.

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

The mod installs one Harmony prefix on `TacticalActor.StartTurn`. The prefix runs before the original body, so it runs before `RestartAbilities` and before `ApplyMistEffects`.

For the actor whose turn is starting, the prefix looks at every `TacticalAbility` on the actor and keeps the `ApplyEffectAbility` instances that meet all of these conditions:

* the ability belongs to the Mist Repeller: it was granted by a `TacticalItem` whose def name contains `MistRepeller`, or the ability or its effect is named with `MistRepeller`;
* `Active` is false, so the ability is passive and not a player-triggered action;
* `EffectDef` is a `RemoveTacticalVoxelEffectDef`;
* `VoxelsToRemove` has the `Mist` flag.

The item check is what ties the fix to the attachment the player is wearing, whatever ability def the item grants. The name check covers the vanilla def and TFTV's `AspidaMistRepeller_AbilityDef` clone. An unrelated passive mist-removal ability, such as a personal perk granted by the actor rather than by the attachment, is left alone.

If a matching ability has `ApplyOnStartTurn` set, the mod leaves it to the game when the game's own guard would apply it: the actor is active, the turn is playing and the ability has a valid target. If that guard would skip the ability and the level is not restoring a save, the mod applies it instead. On the level's first turn this covers the Aspida clone. On the loaded turn the saved-game guard below returns first, so neither the mod nor the game applies it and the next turn does.

For each matching ability it applies the effect once, with the same effect targets that the move path uses: the actor itself for a passive `ApplyOnMove` ability that does not target all targets, otherwise the ability's own `GetTargets`. It calls `Effect.Apply` with the ability's repository and the actor as the source, so application conditions on the effect def (including conditions another mod sets) behave as they do on a move.

The prefix returns nothing and never skips the original method. It changes no defs and no fields outside its own log set. The effect def runs as authored: its application conditions and any `ActorStatModificationPerVoxel` modifications apply at turn start exactly as they do on a move.

Guards:

* dead actors and actors that are not in play are skipped;
* a tactical level that is loading a saved game is skipped, so a load does not apply the effect to state the save was written with;
* each ability is applied at most once per `StartTurn`.

## Movement

The mod does not add a second movement hook. The game's movement code calls `SetPosition` (defined on `ActorComponent`) or `SetTransform` (overridden on `TacticalActorBase`) for navigation, exiting a vehicle, falling without support, a ram and mounted movement. `TacticalActorBase.SetTransform` raises `TacticalLevel.ActorMovedInNewTileEvent` when the actor enters a different tile. `ApplyEffectAbility` handles that event for its `ApplyOnMove` abilities.

A second hook on `SetTransform` would apply the effect twice on each tile change and would also fire on every transform update while the actor is walking. Hooking the level event again would double-apply it. The mod therefore leaves movement to the game and only adds the missing start-of-turn case.

The game raises the event only when the containing tile changes. A reposition inside one tile does not re-run the move handler, and this mod does not change that. An ability that has `ApplyOnMove` clear still will not fire on movement; this mod only makes repeller abilities fire at turn start.

## TFTV compatibility

TFTV is installed as a Workshop mod, so the mod was built around its mist and turn-start code. The mod uses no def GUID and changes no defs. It matches the attachment item and the `MistRepeller` name, plus the effect type and the mist flag.

* TFTV's Aspida vehicle module has its own repeller clone, `AspidaMistRepeller_AbilityDef`, made in `TFTVVehicleRework/Aspida/PsychicJammer.cs`. The clone has `ApplyOnStartTurn` set. The mod leaves it to the game when the game will apply it, and applies it only if the game's own guard would skip it. On the level's first turn the game's `TurnIsPlaying` check can be false, so the mod applies the clone instead. On the first turn after loading a save, the saved-game guard skips the mod and the game's own check skips the clone, so neither applies it and the next turn does. The mod and the game are mutually exclusive per ability, so the effect is applied once in the normal case.
* TFTV prefixes `TacticalActor.ApplyMistEffects` to skip the will point change on turn 1 (`TFTVVanillaFixes/Tactical/WPtoMistLossTacticalVanillaFixes.cs`). TFTV's Anu blimp module adds another prefix on the same method (`AircraftReworkTacticalModules.AnuMistModule`). When the Anu blimp module is present and the actor has an Anu mutation it returns false and replaces the vanilla mist effect; it adds will points only when the actor touches mist and symbiosis is level 2. This mod never patches `ApplyMistEffects`, so both TFTV prefixes keep the final say. The harness applies TFTV's skip-first-turn prefix and checks that the mod has no patch on that method; the Anu prefix is checked in source.
* TFTV has two postfixes on `TacticalActor.StartTurn`: suppression (`TFTVSuppression.cs`) and the SnapBrace audit (`TFTVDrills/DrillsHarmony.cs`). This mod adds a prefix, so both TFTV postfixes still run after the original body. The harness applies both TFTV patch classes and shows the prefix and both postfixes on the same method.
* TFTV's aircraft rework mist repeller (`AircraftReworkTacticalModules.MistRepeller`) patches `TacticalVoxelMatrix.StartTurn` and removes half of the mist on every turn start of the level's first faction. That runs from `TacticalFaction.PlayTurnCrt` before any actor's `StartTurn`, so this mod runs after it and does not interfere. This patch is checked in source; the harness does not apply it.
* A soldier that carries both the Mist Repeller and the Anu mutation will not get the Anu mist benefit while standing still, because the mist is now removed before TFTV's `ApplyMistEffects` prefix reads it. The same happens today when the soldier moves. This is a consequence of the requested change, not a patch conflict.
* TFTV's `PsychicJammer.Change` sets an application condition on the vanilla repeller effect def when the vehicle rework loads. This mod applies the effect through `Effect.Apply`, which evaluates those conditions, so a condition that blocks the move path also blocks the start-of-turn path. The mod does not add or remove conditions.

Other mods that grant a passive mist-removing `ApplyEffectAbility` from an item named with `MistRepeller`, or name the ability or effect with `MistRepeller`, are covered without configuration. A mod that uses a different item and ability name is not.

## Install

1. Close Phoenix Point.
2. Copy the whole `mist-repeller-fix` folder into `<Phoenix Point install>\Mods\`. At minimum the folder needs `meta.json` and `MistRepellerFix.dll`; the loader ignores `src`, `tests`, `README.md` and `build.ps1`.
3. Start the game and enable **Mist Repeller Fix** in the Mods menu.
4. Load a tactical save. A soldier wearing the Mist Repeller should clear the mist around themselves when the soldier's turn starts, before the will point change applies.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against `Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll` and `ModSDK\0Harmony.dll`.

## Verification

* The mod builds with Roslyn 10.0.302 from .NET SDK 10.0.302 against the installed game 1.30.3 assemblies.
* The built assembly was decompiled and checked: the prefix attribute is on `TacticalActor.StartTurn`, `RemovesMist` tests `VoxelsToRemove & 1` for `TacticalVoxelType.Mist`, the ability is skipped when `Active` is set or when `ApplyOnStartTurn` is set and the game's guard passes, and the effect is applied through `Effect.Apply` with the actor as the source.
* `tests/patch-harness/run-harness.ps1` loads the built DLL and the real `Assembly-CSharp.dll` in a plain .NET Framework process and checks:
  * the prefix is attached to `TacticalActor.StartTurn`;
  * every game member the mod calls exists: `ApplyEffectAbility.ApplyEffectAbilityDef`, `TacticalActorBase`, `Repo`, `Source`, `HasValidTargets`, `GetTargets`, `TacticalAbilityTarget.ToEffectTarget`, `TacUtil.GetActorEffectTarget`, `Effect.Apply`, `TacticalItem.TacticalItemDef`, `TacticalItemDef.name`, `RemoveTacticalVoxelEffectDef.VoxelsToRemove`, `TacticalVoxelType.Mist`, `TacticalActorBase.InPlay`, `IsActive`, `IsDead`, `TacticalLevel`, `TacticalLevelController.IsLoadingSavedGame`, `TurnIsPlaying`, and the def fields `ApplyOnMove`, `ApplyOnStartTurn`, `ApplyToAllTargets`, `Active`;
  * the game's `ApplyEffectAbility.OnActorMovedInNewTile` and `TacticalActorBase.SetTransform` still exist, which is the movement path the README relies on;
  * when TFTV.dll is present, TFTV's two `StartTurn` postfixes and its skip-first-turn `ApplyMistEffects` prefix apply on top of this mod, and this mod has no patch on `ApplyMistEffects`. TFTV's `TacticalVoxelMatrix.StartTurn` patch and the Anu blimp `ApplyMistEffects` prefix are checked in source, not applied by the harness.
* Not verified in this environment: a live mission. Phoenix Point was not launched with the mod installed here, so the mist clearing and the will point ordering were checked against the decompiled source, the decompiled built assembly and the patch harness, not observed in play.

## Limits

* The mod finds the repeller by the granting item name, the ability name or the effect name, plus the effect type and voxel flag. If a future game or mod version renames all three so none contains `MistRepeller`, the mod will not find it and will log nothing.
* The mod relies on the repeller ability being passive. If a game or mod version marks it `Active`, the move handler would not run either; in that case this mod also skips it.
* Start-of-turn removal runs for every actor whose turn starts, including AI actors. Only actors that carry a matching passive ability are affected.
* The mod applies at most one removal per matching ability per `StartTurn`. It does not remove mist on `ForceRestartTurn`, because that method does not call `TacticalActor.StartTurn`.
* The mod reports `CanSafelyDisable = false`. Harmony can remove the patch with `UnpatchAll`, but the mod does not unpatch on disable, so a restart is needed.
* The saved-game guard means the mod does nothing while `TacticalLevelController.IsLoadingSavedGame` is true. The next normal turn start applies the removal. The guard reads `IsFromSaveGame && !TurnIsPlaying`, so it depends on the level's turn coroutine not yet running while a save is restored.
* The prefix also runs when the game calls `TacticalActor.StartTurn` outside a normal turn start, such as the `spawn_actor` console command or a mind-control restart. The effect is a no-op when no mist is in range.