# Manufacture Price Cache Fix

A small Phoenix Point mod that rebuilds the cached manufacture price and scrap
reward of recipes whose `ItemDef` cost fields changed at runtime, including
prices frozen at zero before the owning mod assigned the fields.

## Symptom

A recipe appears under Manufacturing with the wrong resource price: usually no
material, tech or mutagen cost at all, even though the mod that adds it sets
those costs, and sometimes an old price after the fields were changed. The scrap
reward can be empty for the same reason.

## Cause

`ItemDef.ManufacturePrice` and `ItemDef.ScrapPrice` are lazy properties. The first
read builds a `ResourcePack` from `ManufactureMaterials`, `ManufactureTech`,
`ManufactureMutagen` and the other cost fields, then caches it in the private
`_manufacturePrice` and `_scrapPrice` fields. Later changes to the fields do not
invalidate the caches.

A mod that assigns costs at runtime is therefore at the mercy of whatever reads
the properties first. If another mod reads them while the fields are still zero,
the empty packs are cached, and every `ManufacturableItem` created afterwards
copies them. If the fields change after non-zero packs were cached, the recipes
keep the old values.

## Observed case

Samnu Manufacturing sets the Chitin armor and weapon costs during geoscape start,
then calls `ItemManufacturing.AddAvailableItem`. Phoenix Manufacturing Control
builds its recipe candidate cache at geoscape start too, and its
`HasDeveloperRecipe` check reads `item.ManufacturePrice` for every def whose cost
fields are all zero. When that scan runs first, it caches empty packs for the
Samnu defs, so the Samnu recipes cost nothing.

The install log shows the order:

```
148s   PhoenixManufacturingControl: Built manufacturing recipe candidate cache
1301s  PhoenixManufacturingControl: Built manufacturing recipe candidate cache
1401s  SamnuManufacturing: Chitin torso added to manufacturing
```

The repair is not specific to Samnu. Any mod pair with the same order of
operations is repaired the same way.

## What this mod does

It installs two Harmony postfixes:

* `ItemManufacturing.AddAvailableItem(ItemDef)`, after the recipe has been added.
* `ManufacturableItem(ItemDef)`, after a recipe has been constructed. This covers
  `SetInitialAvailableItems`, specialization rewards, `ManufacturableItem.Clone`
  and mods that append `new ManufacturableItem(item)` without calling
  `AddAvailableItem`.

For every def either patch sees, it rebuilds the expected price and scrap packs
from the current cost fields and replaces `_manufacturePrice` or `_scrapPrice`
when either cache differs. The cache is synced even when no recipe exists, so a
def whose add was refused is still repaired for later recipes.

When a recipe is present, the patch compares its price with the rebuilt pack. If
the price differs and is not a deliberate multiplier, the patch replaces the
recipe price, updates its points cost when the price cache was stale or the
price was empty, and refreshes the scrap reward when the scrap cache was stale or
the reward was empty.

## Install

1. Close Phoenix Point.
2. Create `<Phoenix Point install>\Mods\manufacture-price-cache-fix\` if needed.
3. Copy `meta.json` and `ManufacturePriceCacheFix.dll` into that folder. The
   `.pdb` is optional and is not needed at runtime.
4. Start the game and enable **Manufacture Price Cache Fix** in the Mods menu.
5. Load the save and open Manufacturing. The costs should be back.

## Behaviour and limits

* Queued items are not repriced. Their stored price is what `Cancel` refunds, so
  leaving the queue alone avoids refunding more than the player paid.
* A price can be repaired downward to zero if the fields are all zero now. The
  patch treats the def fields as the source of truth.
* A uniform discount across at least two resource types, with a current def
  cache, is treated as a deliberate cost multiplier and left alone. Single
  resource packs are always repaired, because any positive single value looks
  like a uniform scale. A stale price that happens to be a multi-resource
  discount can still be mistaken for a multiplier.
* Only the six manufacture resources are compared. A foreign resource type is
  ignored in the comparison and is dropped if the price is rebuilt.
* If `ItemDef._manufacturePrice` or `_scrapPrice` is missing after a game update,
  the mod logs an error. Without the price field it still repairs empty and
  non-uniform prices, but it cannot tell a uniform multiplier from a stale
  uniform price.
* The mod reports `CanSafelyDisable = false`. Harmony can remove patches with
  `UnpatchAll`, but this mod does not unpatch on disable, so a restart is needed.
* The root fix belongs in the mod that assigns costs late: after assigning the
  fields it should clear or rebuild the caches. It can also be fixed in the mod
  that reads early, by reading the private fields instead of the properties
  during a bulk scan.

## Build

```powershell
pwsh -File build.ps1
pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

The script compiles `src\*.cs` with Roslyn from the installed .NET SDK against
`Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`,
`UnityEngine.UI.dll` and `ModSDK\0Harmony.dll`.

## Verification

* `decompiled_source\vanilla\PhoenixPoint\Common\Entities\Items\ItemDef.cs`
  shows both lazy caches being built once from the cost fields.
* `decompiled_source\mods\PhoenixManufacturingControl\...\ManufacturingRecipeUnlocker.cs`
  shows `HasDeveloperRecipe` reading `item.ManufacturePrice` for every
  zero-cost def while `EnsureCandidates` builds the cache.
* `decompiled_source\mods\SamnuManufacturing\...\SamnuManufacturingGeoscape.cs`
  shows the cost fields being assigned after the mod loads, then
  `AddAvailableItem` being called.
* `Player.log` shows Phoenix Manufacturing Control building its cache before
  Samnu adds the items, on both observed geoscape starts.
* The built assembly was decompiled to confirm both patch attributes, the cache
  sync before the recipe check, the points and scrap handling, and the
  multiplier guard.
* Not verified in this environment: a live craft. Phoenix Point was not launched
  with the patch installed here.
