# Impossible Weapon Change

A Phoenix Point mod that undoes TFTV's stat changes to the six ancient-tech
("impossible") weapons. It has two mutually exclusive modes, selected from a
dropdown in the game's mod settings screen:

* **Vanilla** always writes the original ancient-tech stats back after TFTV has
  run.
* **Custom** writes the stats from `ImpossibleWeapons.json` in this mod's
  folder. The shipped JSON contains the vanilla values, so the default Custom
  result is the same as Vanilla.

The mod does not reference `TFTV.dll` at compile time or at run time. It finds
the weapons by def name or GUID and writes the same fields TFTV writes, so it
works with or without TFTV installed.

## What TFTV changes

TFTV 1.1.4.7 has two places that alter these weapons:

* `TFTV.TFTVSpecialDifficulties.DefModifying.NerfImpossibleWeapons` changes the
  payload and the display text.
* `PRMBetterClasses.VariousAdjustments.Change_VariousWeapons` repeats the
  Rebuke shred removal when the same option is on.

The nerf is applied when TFTV's new-game option **Adjust Impossible Weapons** is
on. TFTV has a revert branch for that option, but the branch writes Mattock shock
as 440 and its result depends on the option's state and on TFTV's internal
adjusted flag. This mod writes its selected values after TFTV on every level, so
the selected mode wins regardless of that option.

| Weapon | Def | TFTV nerf | Vanilla restore |
|---|---|---|---|
| Rebuke | `AC_Rebuke_WeaponDef` | Removes Shredding 30 and ArmourShred 10/100%, adds Burning 20 | Blast 90, Shredding 30, ArmourShred 10, shred chance 100% |
| Shard Gun | `AC_ShardGun_WeaponDef` | 12 projectiles, Piercing 10, adds Psychic 1 | Damage 25, Piercing 15, 15 projectiles |
| Mattock | `AC_Mattock_WeaponDef` | 110 damage, removes Shock, adds Syphon 80 | Damage 220, Shock 400 |
| Scorpion | `AC_Scorpion_WeaponDef` | 140 damage, removes Piercing, ArmourPiercing 0, clears both stop flags | Damage 180, Piercing 80, ArmourPiercing 50, both stop flags true |
| Scyther | `AC_Scyther_WeaponDef` | 180 damage, removes Shredding 30 and ArmourShred 10, adds Bleeding 60 | Damage 300, Shredding 30, ArmourShred 10, shred chance 0% |
| Crystal Crossbow | `AC_CrystalCrossbow_WeaponDef` | Changes only the description | Damage 60, Piercing 40 |

When the nerf runs, TFTV also replaces the weapon names and descriptions with
"Impossible ..." text, and replaces the completion text of the Shard Gun,
Scorpion and Scyther research entries. The mod restores the vanilla
localization keys for all of those too.

## Modes

Open **Settings > Mods**, select **Impossible Weapon Change**, and use the
**Impossible weapon stats** dropdown.

* `VANILLA` uses the built-in table in `src\VanillaWeaponStats.cs`. It never
  reads the JSON, so editing the JSON cannot change what Vanilla restores.
* `CUSTOM` reads `ImpossibleWeapons.json` from the folder that contains
  `meta.json`. If the file is missing or cannot be parsed, the mod logs an
  error and falls back to the built-in vanilla table.

The two modes cannot run together because the setting is one enum value.

## JSON format

```json
{
  "schemaVersion": 1,
  "weapons": [
    {
      "def": "AC_Mattock_WeaponDef",
      "guid": "3489e0a7-2d5e-9704-0ada-ae332ebeed49",
      "damageKeywords": [
        { "keyword": "Damage", "value": 220.0 },
        { "keyword": "Shock", "value": 400.0 }
      ],
      "displayNameKey": "KEY_AC_MACE_NAME",
      "descriptionKey": "KEY_AC_MACE_DESCRIPTION"
    }
  ]
}
```

Each weapon entry needs `def` or `guid`. When both are present, the def name is
matched first. A property that is absent is left alone; a property that is
present overwrites the field. `damageKeywords` replaces the whole list. Use an
empty array to remove every keyword.

Supported properties:

| Property | Type | Meaning |
|---|---|---|
| `def` | string | Def name, for example `AC_Rebuke_WeaponDef` |
| `guid` | string | Def GUID, with or without braces |
| `damageKeywords` | array | Replacement `DamageKeywords` list |
| `armourShred` | number | `DamagePayload.ArmourShred` |
| `armourShredProbabilityPerc` | integer | `DamagePayload.ArmourShredProbabilityPerc` |
| `armourPiercing` | number | `DamagePayload.ArmourPiercing` |
| `projectilesPerShot` | integer | `DamagePayload.ProjectilesPerShot` |
| `stopOnFirstHit` | boolean | `DamagePayload.StopOnFirstHit` |
| `stopWhenNoRemainingDamage` | boolean | `DamagePayload.StopWhenNoRemainingDamage` |
| `displayNameKey` | string | Localization key for `ViewElementDef.DisplayName1` |
| `descriptionKey` | string | Localization key for `ViewElementDef.Description` |
| `research` | object | `{ "def": "PX_..._ViewElementDef", "completeKey": "..." }` |

A keyword can be named after a field of `SharedDamageKeywordsDataDef`:

`Damage` (aliases `Standard`, `Ballistic`), `Blast`, `Shredding` (`Shred`),
`Piercing` (`Pierce`), `Shock`, `Syphon`, `Burning`, `Bleeding`, `Psychic`,
`Acid`, `Poisonous`, `Viral`, `Sonic`, `Paralysing`, `Goo`, `Mist`.

You can also use `guid` in place of `keyword`, or a damage keyword def name from
the game. If a keyword cannot be resolved, the mod logs the name and leaves that
weapon unchanged rather than writing half a payload.

The mod caches the parsed file and re-reads it when the file's write time
changes. A mode change, a level start, or a tactical turn then applies the new
values.

## Vanilla values used by this mod

These are the values in both the built-in table and the shipped JSON. Damage and
keyword values come from the official wiki weapon tables, except Mattock Shock,
which uses the 440 value from TFTV's own vanilla-restore branch. The shred,
piercing and stop-flag values that the wiki does not print also come from that
branch.

| Weapon | Keywords | Other payload fields |
|---|---|---|
| Rebuke | Blast 90, Shredding 30 | ArmourShred 10, ArmourShredProbabilityPerc 100 |
| Shard Gun | Damage 25, Piercing 15 | ProjectilesPerShot 15 |
| Mattock | Damage 220, Shock 440 | none changed |
| Scorpion | Damage 180, Piercing 80 | ArmourPiercing 50, StopOnFirstHit true, StopWhenNoRemainingDamage true |
| Scyther | Damage 300, Shredding 30 | ArmourShred 10, ArmourShredProbabilityPerc 0 |
| Crystal Crossbow | Damage 60, Piercing 40 | none changed |

The official wiki, last edited in 2023, lists Mattock shock as 400. TFTV's own
restore branch writes 440, and this mod uses 440. If you want the wiki's 400,
change the Shock entry in `ImpossibleWeapons.json` for Custom mode, or change
`VanillaWeaponStats.cs` and rebuild for Vanilla mode.

## Install

1. Close Phoenix Point.
2. Copy this whole folder to one of these places:
   * `<Phoenix Point install>\Mods\impossible-weapon-change\` (create
     `Mods` if it does not exist), or
   * `%USERPROFILE%\AppData\LocalLow\Snapshot Games Inc\Phoenix Point\Steam\WorkshopTool\impossible-weapon-change\`
     if you cannot write to the install folder.
3. Start the game, enable **Impossible Weapon Change** in the Mods menu, and
   choose Vanilla or Custom in its settings.

`meta.json`, `ImpossibleWeaponChange.dll` and `ImpossibleWeapons.json` must stay
in the same folder. `src`, `tests` and `build.ps1` are not needed at run time.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against
`Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`,
`Newtonsoft.Json.dll`, `netstandard.dll` and the .NET Framework 4.8 reference
assemblies. It needs no NuGet packages.

## Verification

* The TFTV changes were read from `TFTV.dll` 1.1.4.7:
  `TFTVSpecialDifficulties.cs`, `NerfImpossibleWeapons`, and
  `VariousAdjustments.Change_VariousWeapons`. The weapon GUIDs used here are the
  same GUIDs TFTV's switch statements use.
* The damage and keyword values were read from the official wiki pages for
  Berserker, Assault, Heavy, Sniper and Infiltrator weapons. Mattock Shock uses
  the 440 value TFTV's restore branch writes.
* The mod compiles, and the built assembly was decompiled to confirm that the
  config field is a public enum, the six specs are registered, and the patcher
  writes through `DamagePayload.DamageKeywords`, `ArmourShred`,
  `ArmourShredProbabilityPerc`, `ArmourPiercing`, `ProjectilesPerShot`, the two
  stop flags, `ViewElementDef.DisplayName1`, `ViewElementDef.Description` and
  `ResearchViewElementDef.CompleteText`.
* `tests\validate_json.py` checks the shipped JSON for the six expected defs and
  the vanilla keyword values.
* Not verified in this environment: a live in-game run. Phoenix Point was not
  launched here, so the dropdown rendering, the post-TFTV pass and the final
  tooltips have not been observed in a running game.

## Behaviour and limits

* The mod applies its stats at mod enable and on def repository patches, then
  again one frame later, at level start, one frame after the geoscape or
  tactical start hook, and at the start of every tactical turn. The delayed
  passes and the turn pass are there because other mods can write after this
  mod's hook, and TFTV can defer its own tactical start until the deployment
  phase is confirmed.
* `CanSafelyDisable` is false. The defs are changed for the session, so fully
  removing the mod needs a game restart.
* Changing the mode applies the new values immediately in the current level.
  Switching from Custom to Vanilla restores every field the built-in vanilla
  table names. A field that only your custom JSON set and the vanilla table does
  not name stays at its custom value until the next restart. Restart to start
  from pristine defs.
* The mod only writes the fields listed above. It does not touch manufacture
  costs, research requirements, ammo, range, or TFTV's other ancient-tech
  changes.
* A future TFTV version that changes a different field of these weapons leaves
  that new change in place, because the mod does not know about it.
* Any other mod that changes the same fields is overwritten too. Vanilla mode
  always writes the built-in table, and Custom mode always writes the JSON.
