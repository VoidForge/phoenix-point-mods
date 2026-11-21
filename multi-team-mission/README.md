# Multi-Team Missions

A Phoenix Point mod that lets several aircraft parked at the same site feed one
mission's deployment roster, including in TFTV campaigns that run the Aircraft
Rework beta. It also makes TFTV's limited capture capacity the sum of every
aircraft at the site instead of the capacity of a single aircraft.

## Why this mod exists

Vanilla Phoenix Point lets you send more than one aircraft to a mission site and
deploy soldiers from all of them. The deployment screen builds its roster in
`UIStateRosterDeployment`'s constructor from
`GeoMission.GetDeploymentSources(GeoFaction, IGeoCharacterContainer)`. That
method returns the aircraft the mission was started from, plus every other
player vehicle at the same site, plus the site itself when the player owns it.

TFTV 1.1.4.7, with the Aircraft Rework beta on, changes that result. The Harmony
postfix `TFTV.AircraftReworkMissionDeployment.GeoMission_GetDeploymentSource_Patch`
replaces the list with the single starting aircraft for every mission except
Ancient Site Defence and Phoenix Base Defence. The deployment screen therefore
only shows that one aircraft's soldiers, which is the behaviour in
`TFTV.dll`'s `AircraftReworkMissionDeployment.cs`. TFTV has no option that
turns this off; the Aircraft Rework is picked per campaign at new game, stored
in the save, and TFTV refuses to load a save made with the other setting.

This mod restores the vanilla rule without disabling the rework. It patches
`UIStateRosterDeployment`'s constructor and rebuilds the container list with
the vanilla rule, then recomputes the starting selection over every aircraft.

Restoring the roster exposes a second problem. TFTV gives one aircraft the
module effects and the capture slots of a mission, so a squad drawn from several
aircraft still only gets one aircraft's worth of them. The section below
describes what TFTV does. The mod changes the capture slots only and leaves the
module effects on a single aircraft: a module applies to the mission from the
aircraft whose modules TFTV snapshots, and each aircraft that has to carry
captives home brings its own capture slots.

The patch does not fight TFTV for patch order. It runs on the constructor, after
TFTV's `GetDeploymentSources` postfix has already produced the single-aircraft
list, and `EnterState` reads the fields it writes.

The mod also loads without TFTV. In that case the roster is already merged by
the game, and there is no capture capacity to adjust.

## Which aircraft affect a mission

Read from `Assembly-CSharp.dll` (game 1.30.3) and `TFTV.dll` 1.1.4.7.

The tactical module snapshot comes from one aircraft. TFTV's postfix on
`GeoMission.Launch` calls
`AircraftReworkTacticalModules.CheckTacticallyRelevantModulesOnVehicle(__instance.GetLocalAircraft(squad), __instance)`.
That method zeroes eighteen private module fields through
`ClearTacticalDataOnLoad` and then fills them from that one aircraft: scanner,
capture drones, mist repeller, Helios stealth, Blimp mist, Panacea statis
chamber, mutation lab, ground attack weapon, workshop, research and tier values.
`SaveInternalDataForTactical`, called from
`TFTVTactical.RecordTacticalInstanceData`, copies those fields into the 20-slot
array `TFTVAircraftReworkMain.InternalData.ModulesInTactical`, and every
tactical module effect reads that array through `ReadModuleSlot`. Slots 11 and
19 are never written. Exactly one aircraft's modules therefore reach the
tactical level, and the array travels in the tactical instance data, so loading
a tactical save restores the same snapshot.

`GeoMission.GetLocalAircraft(GeoSquad)` is vanilla. It takes the viewer's
non-travelling vehicles at the site, orders them by how many soldiers of the
squad each carries, most first, and returns the first one. Ties fall to the
order of `Site.Vehicles`. With a squad from several aircraft, that is the
aircraft that contributed the most soldiers. The same method also picks the
mission cinematic (`SetMissionLevelCinematic`) and the aircraft that receives
the mission reward (`GeoSite.RegisterMission` passes it to
`GeoFactionReward.Apply`).

Capture slots are a separate TFTV rule and use a different aircraft.
`TFTVCapturePandorans.CheckCaptureCapability(GeoMission)` runs from TFTV's
postfix on `GeoMission.ModifyMissionData` (and on
`GeoAncientSiteMission.ModifyMissionData`) inside `GeoMission.Launch`, and
again from its prefix on `GeoMission.CaptureLiveAlien` when the mission
result is applied. It runs after the deployment screen has closed, so it sees
the squad the player deployed.

With the Aircraft Rework on it asks `GetSquadGeoVehicle`, which walks
`geoMission.Squad.Units` and keeps the aircraft holding the last soldier of
that list (or nothing, when that soldier belongs to the site rather than to a
vehicle). The aircraft is therefore decided by squad order, not by size, and it
can differ from the aircraft picked for the module snapshot. With the rework
off, TFTV instead takes the vehicle with the largest `MaxCharacterSpace`. TFTV
then maps that one aircraft's `VehicleDef` to slot counts: Blimp and masked
Manticore 8, Thunderbird 7, Manticore 6, Helios 5, for the base def and the
Aircraft Rework variant of each. Any other def contributes 0. It adds 8 when that same
aircraft carries the Scylla capture module, which is the module whose
`BonusType` is `GeoVehicleModuleDef.GeoVehicleModuleBonusType.SurvivalOdds`,
and sets `ScyllaCaptureModulePresent` so a Scylla costs 8 slots instead of 16.

The result lands in the static field `TFTVCapturePandorans.AircraftCaptureCapacity`.
The tactical marking code subtracts each marked alien's cost from it, the
capture widget and the secondary-objective gating read it, and
`TFTVTactical.RecordTacticalInstanceData` saves it into
`TFTVTacInstanceData.DeployedAircraftCaptureCapacity`.

A negative value means that no aircraft limit applies. TFTV sets it when the
mission is a final mission, the limited capture option is off, the capture
research is missing, the mission has no alien participant, a Phoenix base
defence has a working containment facility, there is no free containment space,
or no aircraft is found.

## What this version changes about capture slots

The mod installs a postfix on
`TFTVCapturePandorans.CheckCaptureCapability` at run time and replaces the
capacity with the sum over every aircraft the viewer has parked at the mission
site (`GeoSite.GetPlayerVehiclesOnSite`, which is every viewer-owned,
non-travelling vehicle at the site):

* each aircraft contributes the slot count of its `VehicleDef` from the same
  table TFTV uses, and
* each aircraft that carries the Scylla capture module contributes 8 more, and
  any aircraft with the module makes a Scylla cost 8 instead of 16.

The postfix only rewrites a limited value (`0` or more). A negative value stays
as TFTV set it, so the "no aircraft limit" cases above behave as before.

Three aircraft, a Manticore with the Scylla module, a Thunderbird and a Helios,
therefore carry 6 + 8 + 7 + 5 = 26 capture slots between them, where TFTV would
have used one of them.

Both call sites are covered because both go through the patched method, so a
mission result is also applied against the summed capacity.

The tactical capture widget then shows the summed capacity, still capped by the
free containment space. Its aircraft name and icon still come from the single
aircraft TFTV chose; the mod leaves that display alone.

## Install

1. Close Phoenix Point.
2. Copy this whole folder to one of these places:
   * `<Phoenix Point install>\Mods\multi-team-mission\` (create `Mods` if it
     does not exist), or
   * `%USERPROFILE%\AppData\LocalLow\Snapshot Games Inc\Phoenix Point\Steam\WorkshopTool\multi-team-mission\`
     if you cannot write to the install folder.
3. Start the game and enable **Multi-Team Missions** in the Mods menu.

`meta.json` and `MultiTeamMissions.dll` must stay in the same folder. The
source files, `tests` and `build.ps1` are not needed at runtime.

## Use

1. Send two or more aircraft to the mission site. The geoscape does not move
   aircraft as a group, so order each one separately and wait until all of them
   have arrived.
2. Start the mission from either aircraft. The deployment roster now shows one
   group per aircraft at the site, in a normal scrollable roster.
3. Tick the soldiers you want across the groups.

When the screen opens, the game preselects soldiers with its usual default
selection (`GetDefaultDeploymentSetup`), which fills up to the mission's
`MaxPlayerUnits`, now taken from all aircraft. Any other soldier in the roster
can be ticked afterwards.

The game disables the row button of soldiers that belong to any container other
than the one the screen was opened from. The mod re-enables those rows on the
deployment screen, so soldiers from the second aircraft can be clicked and shown
in the squad bay like the first aircraft's soldiers.

## Behaviour and limits

* No deployment cap is added by this mod. With the Aircraft Rework on, TFTV's
  own `CheckForDeployment` replacement enables the Deploy button as soon as one
  soldier is selected, so the roster does not limit the squad by deployment
  space. With the rework off, the game's own check applies and TFTV's
  **Unlimited Deployment** option still raises its maximum to 99.
* Only the interactive deployment screen is changed. Missions that skip it
  (ambushes and scripted missions) still deploy from the aircraft that triggered
  them, as in the game and in TFTV. The capture slot patch applies to those
  missions all the same: it sums every viewer aircraft at the site, whatever the
  mission type, so any other aircraft parked there is counted too.
* Mission types with `DeployOnlyFromActiveVehicle` stay single-aircraft. That is
  the game's own rule for those missions.
* Every aircraft parked at the site adds its capture slots, including one that
  contributes no soldiers. Recall or move the aircraft you do not want counted.
* The summed capacity stops matching what the base can store. The marking code
  and the capture list are limited by `AircraftCaptureCapacity`, while the
  reward step drops captured units that the containment facilities cannot hold
  (`GeoFactionReward.GiveCapturedAliens` checks `HasSpaceToCaptureUnit`). With
  the sum a player can mark more aliens than containment will accept and see the
  extra ones discarded when the mission result is applied. The widget still
  shows the smaller of the aircraft capacity and the free containment space.
* If that smaller number is above 24, the capture widget needs a fifth row of
  alien panels and draws it below its own background. The rows still work; this
  is a display limit that needs a very large containment space.
* Module effects other than capture slots still come from one aircraft, the one
  with the most soldiers of the squad, as described above. The mod does not
  change that.
* The capture slot patch needs TFTV. Without TFTV there is no `CheckCaptureCapability`
  to patch, the mod logs that once, and retries on the next mission launch.
* A tactical save made before this version keeps the capacity it was saved with,
  because TFTV restores the value from the instance data.
* Disabling the mod in the Mods menu requires a game restart, because its
  Harmony patches stay installed for the session.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with the Roslyn compiler from the installed
.NET SDK against the game's `Assembly-CSharp.dll`, `UnityEngine` assemblies and
`ModSDK\0Harmony.dll`, and writes `MultiTeamMissions.dll` next to `meta.json`.
It needs no NuGet packages and does not reference `TFTV.dll`; the TFTV type and
members are resolved by reflection when the patch is installed.

## Tests

```powershell
pwsh -File tests\run-harness.ps1
pwsh -File tests\run-harness.ps1 -TftvDll "D:\Steam\...\TFTV.dll"
```

The harness loads the game assemblies and `TFTV.dll` and checks what can be
checked without the Unity player: that TFTV still has
`TFTVCapturePandorans.CheckCaptureCapability(GeoMission)` and the two static
fields the patch reads and writes, that `Type.GetType("TFTV.TFTVCapturePandorans, TFTV")`
resolves, that the mod does not reference `TFTV.dll`, and that the slot table
gives 8, 7, 6 and 5 for the ten aircraft defs TFTV lists and 0 for anything
else. It also calls `SumCaptureSlots` on plain data: three aircraft come to 26,
one Helios comes to 5, no aircraft come to 0, a def name list longer than the
module list counts the missing entries as aircraft without the module, and an
unknown def contributes only its module slots.

It then checks that Harmony accepts the `object[] __args` postfix and runs it on
a patched stand-in method. That proves the signature and the injection; in the
harness the postfix stops at its install guard, so the summing loop and the field
writes are covered by `SumCaptureSlots` and by reading the decompiled assembly,
not by driving a mission.

## Verification

* The vanilla and TFTV behaviour above was read from the installed assemblies:
  `Assembly-CSharp.dll` (`GeoMission.GetDeploymentSources`,
  `GeoMission.GetLocalAircraft`, `UIStateRosterDeployment`) and `TFTV.dll`
  1.1.4.7 (`AircraftReworkMissionDeployment`,
  `AircraftReworkTacticalModules.CheckTacticallyRelevantModulesOnVehicle`,
  `TFTVCapturePandorans`, `TFTVTactical`, `CaptureTacticalWidget`).
* `tests\run-harness.ps1` passes against the installed game and `TFTV.dll`.
  The harness cannot attach the postfix to TFTV's method: Harmony prepares the
  target type, which runs TFTV's static initializer, which calls
  `GameUtl.Game()` and needs the Unity player. The harness proves that with
  `RuntimeHelpers.RunClassConstructor` rather than by matching an exception
  message. In the game TFTV is enabled before any mission, so its initializer has
  already run when the patch is installed, and the harness reports the attach as
  unverified rather than passed.
* Not verified: a live mission in the game, and therefore the summed value as
  the game computes it, including the attachment of the postfix to TFTV's method
  and the field writes. `GeoVehicle` and `GeoSite` are MonoBehaviours, so no
  aircraft or site can be built outside the game to drive the postfix.

## Changelog

### 1.2.0

* Capture capacity is now the sum of every aircraft parked at the mission site,
  with the Scylla capture module counted on each aircraft that carries it. TFTV
  used one aircraft, chosen by squad order.
* Patching is retried on every mission launch, so the mod also patches TFTV when
  TFTV's assembly is loaded after this mod's.

### 1.1.0

* Soldiers from the second and later aircraft can be clicked in the deployment
  roster. The game had disabled their row buttons because they are not in the
  container the screen was opened from.
