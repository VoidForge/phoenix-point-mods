# Better Missionary Center

A Phoenix Point mod that makes immigration into a haven with a missionary center
depend on food. Three decimal fields in the mod settings panel control it, and each
one can be set on its own.

## What changes

For every haven pair the base game connects, the missionary haven i and a haven j
inside its influence range, the amount of people that move is

    round(vanilla amount
          * overall
          * (j is in food deficit ? deficit source : 1)
          * (i has a food surplus ? 1 : no surplus))

The vanilla amount is whatever the install uses as its immigration rate. With TFTV
installed that is TFTV's rate, otherwise it is the base game's
`min(j.Population, ceil(j.Population * PopulationDrainPart))`.

The three fields, with their defaults:

| Field | Default | What it multiplies |
|---|---|---|
| No food surplus | 0 | The whole amount when the missionary haven itself has no food surplus. 0 means its missionary center attracts nobody. |
| Source in food deficit | 2 | One source haven's share, when that haven is starving. 1 leaves it unchanged. |
| Overall immigration | 1 | Every amount, whatever the food situation. |

Setting all three to 1 reproduces the unmodified game. "Food surplus" and "food
deficit" use the game's own starvation boundary: a haven is in deficit when
`ZonesStats.GetTotalHavenOutput().Food` is below its `Population`, which is the
comparison `GeoHaven.GetDyingPopulation` already makes. Equality counts as a surplus.

## How the daily tick is taken over

`GeoHaven.UpdatePerDay` moves missionary population in two places. `GetPopulationChange`
returns the starvation loss plus the immigration total, and the game adds that total to
the missionary haven. A second loop in the same method subtracts the same total from every
haven in range. Both read `HavenZonesStats.PopulationDrainPart`.

The mod runs three Harmony patches:

1. A prefix on `GeoHaven.UpdatePerDay` at priority First. It reads the real drain part,
   computes the amount for every source haven with the configured factors, stores the list,
   and sets `PopulationDrainPart` to 0 for that haven through its private setter, so neither
   base game drain path moves anybody in this tick. Writing the property matters: a Harmony
   prefix on an auto-property getter can be bypassed when the runtime inlines that getter
   into its callers, and a field write cannot.
2. A prefix on `GeoHaven.GetPopulationChange` at priority First, which returns
   `-starvation + stored total` and records that the game is about to add that total. The
   game uses the value to add population to the missionary haven, and the haven details
   panel and population tooltip call the same method, so the panel shows the number that
   actually moves.
3. A prefix on the `HavenZonesStats.PopulationDrainPart` getter that reports 0 as well,
   for the case where the private setter cannot be resolved. Outside one of these ticks
   every reader sees the real value, because the setter is restored when the tick settles.

The postfix on `UpdatePerDay` at priority Last subtracts each stored amount from its source
haven, but only when step 2 recorded that the total was reported. On a normal day the
missionary haven gains exactly what the sources lose, because both sides come from one list.
The condition covers the two ways a tick can fail to apply the gain: Harmony runs postfixes
only when the body returns normally, so a body that throws after the population change is
settled by the finalizer instead, and a tick that another mod skips with a prefix returning
false never reaches the population change at all.

Amounts are rounded half to even, which is what `Mathf.RoundToInt` does, and capped at the
source haven's population, so a factor above 1 cannot take more people than the haven has.

When every factor that applies to a haven is 1, the mod leaves that tick alone and the
base machinery runs unchanged.

## TFTV and other mods

`decompiled_source\mods\TFTV\TFTV\MissionaryCenterPopulationDrainPatches.cs` replaces
the immigration amount with `CalculateDrainAmount`, which refuses to drain havens of the
missionary haven's own faction and cuts the amount to a tenth, with a floor of 1, for a
haven below half of `MinPopulationFunctioningHaven`. It also zeroes
`PopulationDrainPart` for the duration of `UpdatePerDay` and applies its own drain from a
postfix.

The mod uses that method as the base rate. It is private, so it is found with
`AccessTools.DeclaredMethod` and called through reflection. If TFTV is absent, or its
method cannot be found or throws, the mod logs that once and uses the vanilla formula, so
TFTV's own-faction exemption and low-population trickle apply only while TFTV is present.

The two mods do not both apply a drain, and this does not depend on the order the mods are
enabled in. Both work through Harmony priorities, which are sorted when the patch is
applied:

* The mod's `UpdatePerDay` prefix runs at 800, TFTV's at 400, so TFTV's prefix reads a
  drain part of 0 and returns without recording anything. Its postfix then sees its own
  saved state of 0 and does nothing.
* The mod's `GetPopulationChange` prefix returns false, which skips the original and every
  lower-priority prefix that would decide the result, TFTV's replacement among them.
  Prefixes with a void return are not skipped, they run and simply cannot change the value.

`tests\patch-harness` applies both mods' patch classes to the installed
`Assembly-CSharp.dll` and prints the resulting order, which is how that arrangement was
checked.

If another mod zeroes `PopulationDrainPart` in a way not listed here, the mod sees a
drain part of 0 on zones that still drain, leaves that haven's tick to the other mod, and
logs it once.

## Settings

The game reads public float fields of a `ModConfig` subclass and renders them as decimal
input boxes in Home, Mods, Mod settings. Values are clamped to the range 0 to 100 as soon as
the panel reports a change, and clamped again whenever they are used: a negative value or
NaN becomes 0, and anything above 100 becomes 100. A clamped change is logged once. The game
stores the values in `ModConfig.json` in its platform data folder, next to its other mod
configs. Clearing a field entirely stores 0, because the panel turns an unparseable entry
into the default value of the field's type, so clearing "Overall immigration" stops
immigration rather than restoring 1.

## Install

1. Close Phoenix Point.
2. Create `<Phoenix Point install>\Mods\better-missionary-center\` if needed.
3. Copy `meta.json` and `BetterMissionaryCenter.dll` into that folder. The `.pdb` is
   optional and is not needed at runtime.
4. Start the game, open Mods, and enable **Better Missionary Center**.
5. Open Mod settings to change the three fields.

The mod reports `CanSafelyDisable = false`. Harmony patches stay installed for the
session, so turning the mod off needs a restart.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against
`Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`,
`UnityEngine.UI.dll` and `ModSDK\0Harmony.dll`.

## Verification

Checked here:

* `pwsh -File tests\run-harness.ps1` compiles `src\ImmigrationMath.cs` on its own and
  runs 28 checks of the factor combination, the rounding, the population cap and the
  settings clamp. All pass.
* `pwsh -File tests\patch-harness\run-harness.ps1` loads the installed
  `Assembly-CSharp.dll`, the installed `0Harmony.dll`, the built mod DLL and the installed
  TFTV DLL, applies every patch class, and reports what is attached to
  `GeoHaven.UpdatePerDay`, `GeoHaven.GetPopulationChange` and
  `HavenZonesStats.get_PopulationDrainPart`. It confirms the priorities above, and that
  `BaseDrainRate.Resolve` finds
  `TFTV.MissionaryCenterPopulationDrainPatches.CalculateDrainAmount(GeoHaven, GeoHaven,
  Single)`.
* The harness also confirms that `PopulationDrainPart` can be written through its private
  setter, which is what the suppression of the base drain uses.
* The built assembly was decompiled and read back: the three patch classes, the stored
  run state, the suppression and the TFTV reflection are as described here.
* An independent review of an earlier build found two conservation defects on the exception
  paths: a throw inside the projection charged the sources without the matching gain, and a
  throw after the population change skipped the source losses. Both are fixed by the settle
  rule described above, which charges the sources only after the total was reported. The
  same review found the getter-based suppression open to runtime inlining, which is why the
  property is now written as well.
* `decompiled_source\vanilla\PhoenixPoint\Geoscape\Entities\GeoHaven.cs` shows both
  drain paths and the starvation comparison; `HavenZonesStats.cs` shows how
  `PopulationDrainPart` is summed from zones.

Not checked here: a live geoscape day. Phoenix Point was not launched with the mod
installed, so the migration amounts, the panel readout and the TFTV interaction were
reasoned from the decompiled code and the patch harness, not observed in a running game.

## Known limits

* A haven whose food output cannot be read, because the owning faction's modifiers are still
  unassigned, is treated as fed. That covers both sides of the formula: such a source keeps
  factor 1 for "Source in food deficit", and such a missionary haven keeps factor 1 for "No
  food surplus".
* Rounding can drop a small amount. A base amount of 1 with a factor of 0.5 gives 0
  immigrants.
* A starving source with a large factor can lose its whole population in one day and be
  destroyed, the same way the base drain destroys a haven it empties.
* If another mod installs a `GetPopulationChange` prefix at a priority above 800 that
  returns false, this mod never reports its total, so it charges the sources nothing either.
  That haven's immigration follows the other mod's number for the day, and population stays
  paired.
* A tick that another mod skips with an `UpdatePerDay` prefix returning false keeps
  everyone in place: the body never reports the total, so no source is charged.
* A source whose site stops functioning between planning and settling keeps its people, since
  the amount is not removed from a site that no longer exists. The missionary haven's gain can
  exceed the losses in that case.
* TFTV decides some incident conditions from `GetPopulationChange() < 0`, and that number now
  includes this mod's amount. With the default "No food surplus" of 0, a missionary haven whose
  immigration used to offset its starvation deaths can now count as starving for those
  conditions.
* The mod does not change which havens are in range, which havens count as sources, or the
  faction rules. Those stay whatever the base game and TFTV use.

## Files

```
meta.json                          mod metadata read by the game
BetterMissionaryCenter.dll         the built mod
src/MissionaryCenterMod.cs         ModMain: config access, patch installation
src/MissionaryCenterConfig.cs      the three settings fields
src/ImmigrationMath.cs             the formula, rounded and clamped, no game types
src/HavenFood.cs                   food surplus and deficit from the game's own numbers
src/BaseDrainRate.cs               TFTV's rate through reflection, vanilla formula otherwise
src/ImmigrationRun.cs              the per-tick plan, the suppression, the source losses
src/MissionaryCenterPatches.cs     the three Harmony patch classes
src/Log.cs                         ModLogger wrapper
tests/run-harness.ps1              builds and runs the formula checks
tests/Program.cs                   the 28 formula checks
tests/patch-harness/               applies the patches to the installed game assembly
```
