using System;
using System.Reflection;
using HarmonyLib;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.Entities.Items;
using PhoenixPoint.Modding;

namespace ManufacturePriceCacheFix
{
    /// <summary>
    /// ItemDef.ManufacturePrice and ItemDef.ScrapPrice build their ResourcePack from
    /// the ManufactureMaterials/Tech/Mutagen and related fields on first read, then
    /// cache it in the private _manufacturePrice and _scrapPrice fields. Some mods
    /// assign those fields at runtime, after another mod has already read the
    /// properties. The cached packs keep the old values, and every recipe created
    /// afterwards copies them: an empty price if the fields were still zero, a stale
    /// non-zero price if the fields changed.
    ///
    /// Observed case: Samnu Manufacturing sets the Chitin costs at geoscape start, but
    /// Phoenix Manufacturing Control reads ManufacturePrice for every zero-cost ItemDef
    /// while it builds its recipe candidate cache, and that scan runs first. The result
    /// is Samnu recipes that cost no materials, tech or mutagen.
    ///
    /// This mod patches AddAvailableItem and the ManufacturableItem(ItemDef)
    /// constructor. It rebuilds the def caches from the current fields whenever a def
    /// is seen, and rebuilds the recipe price and scrap reward when the cached data was
    /// stale or the price is empty. A uniform discount across two or more resource
    /// types with a current cache is treated as a deliberate multiplier and left alone.
    /// </summary>
    public sealed class ManufacturePriceCacheFixMod : ModMain
    {
        // The mod does not unpatch on disable, so the game must not unload it in place.
        public override bool CanSafelyDisable => false;

        public override void OnModEnabled()
        {
            Log.Logger = Logger;
            PriceRepair.Initialize();

            Harmony harmony = HarmonyInstance as Harmony;
            if (harmony == null)
            {
                Log.Error("Harmony instance is missing; cannot patch manufacturing prices.");
                return;
            }

            Patch(harmony, typeof(AddAvailableItemPatch));
            Patch(harmony, typeof(ManufacturableItemConstructorPatch));
        }

        private static void Patch(Harmony harmony, Type patchType)
        {
            try
            {
                harmony.CreateClassProcessor(patchType).Patch();
                Log.Info("Applied patch " + patchType.Name + ".");
            }
            catch (Exception ex)
            {
                Log.Error("Could not apply patch " + patchType.FullName + ".", ex);
            }
        }
    }

    [HarmonyPatch(typeof(ItemManufacturing), "AddAvailableItem", new Type[] { typeof(ItemDef) })]
    internal static class AddAvailableItemPatch
    {
        private static void Postfix(ItemManufacturing __instance, ItemDef item)
        {
            try
            {
                // The recipe is null when the def has no ManufacturableTag or the
                // add was refused. The caches still need syncing for later recipes.
                ManufacturableItem recipe = __instance != null && item != null
                    ? __instance.GetManufacturableItemByDef(item)
                    : null;
                PriceRepair.Repair(item, recipe);
            }
            catch (Exception ex)
            {
                Log.Error("Price repair after AddAvailableItem failed.", ex);
            }
        }
    }

    [HarmonyPatch(typeof(ManufacturableItem), MethodType.Constructor, new Type[] { typeof(ItemDef) })]
    internal static class ManufacturableItemConstructorPatch
    {
        private static void Postfix(ManufacturableItem __instance, ItemDef def)
        {
            try
            {
                // Covers SetInitialAvailableItems, specialization rewards and any mod
                // that appends new ManufacturableItem(def) without AddAvailableItem.
                PriceRepair.Repair(def, __instance);
            }
            catch (Exception ex)
            {
                Log.Error("Price repair after ManufacturableItem construction failed.", ex);
            }
        }
    }

    internal static class PriceRepair
    {
        private const float AmountTolerance = 0.01f;

        private static readonly ResourceType[] CostTypes =
        {
            ResourceType.Tech,
            ResourceType.Materials,
            ResourceType.Mutagen,
            ResourceType.LivingCrystals,
            ResourceType.Orichalcum,
            ResourceType.ProteanMutane
        };

        private static FieldInfo _priceCacheField;
        private static FieldInfo _scrapCacheField;
        private static bool _initialized;

        internal static void Initialize()
        {
            _priceCacheField = ResolveField(typeof(ItemDef), "_manufacturePrice");
            _scrapCacheField = ResolveField(typeof(ItemDef), "_scrapPrice");
            _initialized = true;

            if (_priceCacheField == null)
            {
                Log.Error("ItemDef._manufacturePrice was not found; uniform prices cannot be verified against the def cache.");
            }
            if (_scrapCacheField == null)
            {
                Log.Error("ItemDef._scrapPrice was not found; scrap rewards will not be repaired.");
            }
        }

        internal static void Repair(ItemDef def, ManufacturableItem recipe)
        {
            if (def == null)
            {
                return;
            }

            EnsureInitialized();

            ResourcePack expectedPrice = BuildPrice(def);
            ResourcePack expectedScrap = BuildScrap(def);

            bool priceCacheStale = _priceCacheField != null && IsCacheStale(_priceCacheField, def, expectedPrice);
            if (priceCacheStale)
            {
                _priceCacheField.SetValue(def, expectedPrice);
            }

            bool scrapCacheStale = _scrapCacheField != null && IsCacheStale(_scrapCacheField, def, expectedScrap);
            if (scrapCacheStale)
            {
                _scrapCacheField.SetValue(def, expectedScrap);
            }

            if (recipe == null)
            {
                return;
            }

            bool priceDiffers = !SamePrice(recipe.ManufacturePrice, expectedPrice);
            bool priceEmpty = IsEmpty(recipe.ManufacturePrice);
            bool deliberateScale = !priceCacheStale && IsUniformScale(recipe.ManufacturePrice, expectedPrice);

            if (priceDiffers && !deliberateScale)
            {
                recipe.ManufacturePrice = new ResourcePack(expectedPrice);

                // Only touch the points cost when the recipe was built from stale def
                // data. A non-uniform price mismatch alone may belong to a per-recipe
                // points value that this mod should not overwrite.
                if (priceCacheStale || priceEmpty)
                {
                    recipe.CostInManufacturePoints = (int)def.ManufacturePointsCost;
                }

                Log.Info("Repaired stale manufacture price for " + def.name + ".");
            }

            if (scrapCacheStale || (IsEmpty(recipe.ScrapReward) && !IsEmpty(expectedScrap)))
            {
                recipe.ScrapReward = new ResourcePack(expectedScrap);
            }
        }

        private static void EnsureInitialized()
        {
            if (!_initialized)
            {
                Initialize();
            }
        }

        private static FieldInfo ResolveField(Type type, string name)
        {
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                FieldInfo field = current.GetField(
                    name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }
            }
            return null;
        }

        private static bool IsCacheStale(FieldInfo field, ItemDef def, ResourcePack expected)
        {
            ResourcePack cached = field.GetValue(def) as ResourcePack;
            return cached == null || !SamePrice(cached, expected);
        }

        private static ResourcePack BuildPrice(ItemDef def)
        {
            return new ResourcePack(
                new ResourceUnit(ResourceType.Tech, def.ManufactureTech),
                new ResourceUnit(ResourceType.Materials, def.ManufactureMaterials),
                new ResourceUnit(ResourceType.Mutagen, def.ManufactureMutagen),
                new ResourceUnit(ResourceType.LivingCrystals, def.ManufactureLivingCrystals),
                new ResourceUnit(ResourceType.Orichalcum, def.ManufactureOricalcum),
                new ResourceUnit(ResourceType.ProteanMutane, def.ManufactureProteanMutane));
        }

        private static ResourcePack BuildScrap(ItemDef def)
        {
            // Mirrors ItemDef.ScrapPrice: floor(field / 2) per resource.
            return new ResourcePack(
                new ResourceUnit(ResourceType.Tech, (float)Math.Floor(def.ManufactureTech / 2f)),
                new ResourceUnit(ResourceType.Materials, (float)Math.Floor(def.ManufactureMaterials / 2f)),
                new ResourceUnit(ResourceType.Mutagen, (float)Math.Floor(def.ManufactureMutagen / 2f)),
                new ResourceUnit(ResourceType.LivingCrystals, (float)Math.Floor(def.ManufactureLivingCrystals / 2f)),
                new ResourceUnit(ResourceType.Orichalcum, (float)Math.Floor(def.ManufactureOricalcum / 2f)),
                new ResourceUnit(ResourceType.ProteanMutane, (float)Math.Floor(def.ManufactureProteanMutane / 2f)));
        }

        private static bool IsEmpty(ResourcePack pack)
        {
            return pack == null || pack.IsEmpty;
        }

        private static bool IsUniformScale(ResourcePack actual, ResourcePack expected)
        {
            if (actual == null || expected == null)
            {
                return false;
            }

            float ratio = float.NaN;
            int nonZeroTypes = 0;

            for (int i = 0; i < CostTypes.Length; i++)
            {
                ResourceType type = CostTypes[i];
                float have = Amount(actual, type);
                float want = Amount(expected, type);

                if (want == 0f)
                {
                    if (Math.Abs(have) > AmountTolerance)
                    {
                        return false;
                    }
                    continue;
                }

                nonZeroTypes++;
                if (float.IsNaN(ratio))
                {
                    ratio = have / want;
                    continue;
                }

                if (Math.Abs(have - want * ratio) > AmountTolerance)
                {
                    return false;
                }
            }

            // A single-resource pack makes every positive value look like a uniform
            // scale, so only multi-resource discounts are accepted as multipliers.
            if (nonZeroTypes < 2)
            {
                return false;
            }

            return !float.IsNaN(ratio) && ratio > AmountTolerance && ratio < 1f;
        }

        private static bool SamePrice(ResourcePack pack, ResourcePack expected)
        {
            // Only the six manufacture resources are compared. A foreign resource type
            // is ignored here and is dropped if the price is rebuilt.
            return SameAmount(pack, ResourceType.Tech, Amount(expected, ResourceType.Tech))
                && SameAmount(pack, ResourceType.Materials, Amount(expected, ResourceType.Materials))
                && SameAmount(pack, ResourceType.Mutagen, Amount(expected, ResourceType.Mutagen))
                && SameAmount(pack, ResourceType.LivingCrystals, Amount(expected, ResourceType.LivingCrystals))
                && SameAmount(pack, ResourceType.Orichalcum, Amount(expected, ResourceType.Orichalcum))
                && SameAmount(pack, ResourceType.ProteanMutane, Amount(expected, ResourceType.ProteanMutane));
        }

        private static bool SameAmount(ResourcePack pack, ResourceType type, float expected)
        {
            return Math.Abs(Amount(pack, type) - expected) <= AmountTolerance;
        }

        private static float Amount(ResourcePack pack, ResourceType type)
        {
            if (pack == null || pack.Values == null)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < pack.Values.Count; i++)
            {
                ResourceUnit unit = pack.Values[i];
                if (unit.Type == type)
                {
                    total += unit.Value;
                }
            }
            return total;
        }
    }

    internal static class Log
    {
        internal static ModLogger Logger;

        internal static void Info(string message)
        {
            try
            {
                if (Logger != null) Logger.LogInfo(message);
            }
            catch
            {
            }
        }

        internal static void Error(string message, Exception ex = null)
        {
            try
            {
                if (Logger != null) Logger.LogError(message, ex);
            }
            catch
            {
            }
        }
    }
}
