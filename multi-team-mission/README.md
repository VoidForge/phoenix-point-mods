# Multi-Team Missions

A Phoenix Point mod that lets several aircraft parked at the same site feed one
mission's deployment roster, including in TFTV campaigns that run the Aircraft
Rework beta.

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
That is all it does. It adds no deployment limit and changes no limit check: the
deployment screen behaves exactly as it did before, apart from showing the other
aircraft's soldiers.

The patch does not fight TFTV for patch order. It runs on the constructor, after
TFTV's `GetDeploymentSources` postfix has already produced the single-aircraft
list, and `EnterState` reads the fields it writes.

The mod also loads without TFTV. In that case the roster is already merged by
the game and the mod changes nothing.

## Install

1. Close Phoenix Point.
2. Copy this whole folder to one of these places:
   * `<Phoenix Point install>\Mods\multi-team-mission\` (create `Mods` if it
     does not exist), or
   * `%USERPROFILE%\AppData\LocalLow\Snapshot Games Inc\Phoenix Point\Steam\WorkshopTool\multi-team-mission\`
     if you cannot write to the install folder.
3. Start the game and enable **Multi-Team Missions** in the Mods menu.

`meta.json` and `MultiTeamMissions.dll` must stay in the same folder. The
source files and `build.ps1` are not needed at runtime.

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
  them, as in the game and in TFTV.
* Mission types with `DeployOnlyFromActiveVehicle` stay single-aircraft. That is
  the game's own rule for those missions.
* TFTV uses a single aircraft for the modules that affect a mission. The
  tactical module check at `GeoMission.Launch` uses the squad's "local
  aircraft", which the game picks as the aircraft contributing the most
  soldiers. Its capture-drones salvage check in the deployment screen uses the
  first player aircraft on the site instead. With a mixed squad, module effects
  can therefore come from an aircraft that contributes few or no soldiers.
* Disabling the mod in the Mods menu requires a game restart, because its
  Harmony patch stays installed for the session.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with the Roslyn compiler from the installed
.NET SDK against the game's `Assembly-CSharp.dll`, `UnityEngine` assemblies and
`ModSDK\0Harmony.dll`, and writes `MultiTeamMissions.dll` next to `meta.json`.
It needs no NuGet packages.

## Verification

* The vanilla and TFTV behaviour above was read from the installed assemblies:
  `Assembly-CSharp.dll` (`GeoMission.GetDeploymentSources`,
  `UIStateRosterDeployment`) and `TFTV.dll` 1.1.4.7
  (`AircraftReworkMissionDeployment`).
* The built mod was loaded into a .NET Framework harness together with the
  game's `Assembly-CSharp.dll` and `0Harmony.dll`. The harness applied the
  roster patch, confirmed that Harmony patched the constructor, and confirmed
  that the private fields the mod reads exist. The row patch's target method,
  fields and filter enum were checked by reflection; the harness cannot detour
  that method because it runs on .NET Framework instead of Unity's Mono, which
  also blocks `UIStateRosterDeployment.EnterState` (a method TFTV patches in
  game).
* The source was also reviewed independently against the decompiled game and
  TFTV assemblies. That review found no blockers; its minor findings (the field
  binding diagnostic, the order in which the two fields are written, the
  `meta.json` description and the build script's SDK selection) were fixed.
* Not verified: a live mission in the game. The patch targets and the roster
  logic were checked against the assemblies, but the mod has not been played
  through a mission in this environment.
## Changelog

### 1.1.0

* Soldiers from the second and later aircraft can be clicked in the deployment
  roster. The game had disabled their row buttons because they are not in the
  container the screen was opened from.
