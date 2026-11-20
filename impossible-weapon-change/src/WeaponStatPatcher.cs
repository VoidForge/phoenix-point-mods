using System;
using System.Collections.Generic;
using Base.Defs;
using Base.UI;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.UI;
using PhoenixPoint.Tactical.Entities;
using PhoenixPoint.Tactical.Entities.DamageKeywords;
using PhoenixPoint.Tactical.Entities.Weapons;

namespace ImpossibleWeaponChange
{
    internal static class WeaponStatPatcher
    {
        private static bool _missingKeywordsReported;

        internal static int Apply(DefRepository repo, SharedData shared, IList<WeaponSpec> specs)
        {
            if (repo == null || shared == null || specs == null)
            {
                return 0;
            }

            SharedDamageKeywordsDataDef keywords = shared.SharedDamageKeywords;
            if (keywords == null)
            {
                if (!_missingKeywordsReported)
                {
                    _missingKeywordsReported = true;
                    Log.Error("SharedData.SharedDamageKeywords is null; the ancient weapon stats were not applied.");
                }

                return 0;
            }

            int changed = 0;
            foreach (WeaponSpec spec in specs)
            {
                if (spec == null)
                {
                    continue;
                }

                try
                {
                    changed += ApplyOne(repo, keywords, spec);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not apply impossible weapon stats for '" + Describe(spec) + "'.", ex);
                }
            }

            return changed;
        }

        private static int ApplyOne(DefRepository repo, SharedDamageKeywordsDataDef keywords, WeaponSpec spec)
        {
            ResolvedWeapon resolved = Resolve(repo, keywords, spec);
            if (resolved == null)
            {
                return 0;
            }

            WeaponDef weapon = resolved.Weapon;
            DamagePayload payload = weapon.DamagePayload;
            if (payload == null)
            {
                Log.Error("Weapon '" + weapon.name + "' has no DamagePayload.");
                return 0;
            }

            int changed = 0;

            if (resolved.Keywords != null && !KeywordsEqual(payload.DamageKeywords, resolved.Keywords))
            {
                // TFTV mutates this list in place. Doing the same keeps any UI
                // or damage-prediction code that cached the list reference in
                // sync with the new contents.
                if (payload.DamageKeywords == null)
                {
                    payload.DamageKeywords = new List<DamageKeywordPair>(resolved.Keywords.Count);
                }
                else
                {
                    payload.DamageKeywords.Clear();
                }

                foreach (ResolvedKeyword keyword in resolved.Keywords)
                {
                    payload.DamageKeywords.Add(new DamageKeywordPair
                    {
                        DamageKeywordDef = keyword.Def,
                        Value = keyword.Value,
                    });
                }

                changed++;
            }

            if (spec.ArmourShred.HasValue && !NearlyEqual(payload.ArmourShred, spec.ArmourShred.Value))
            {
                payload.ArmourShred = spec.ArmourShred.Value;
                changed++;
            }

            if (spec.ArmourShredProbabilityPerc.HasValue
                && payload.ArmourShredProbabilityPerc != spec.ArmourShredProbabilityPerc.Value)
            {
                payload.ArmourShredProbabilityPerc = spec.ArmourShredProbabilityPerc.Value;
                changed++;
            }

            if (spec.ArmourPiercing.HasValue && !NearlyEqual(payload.ArmourPiercing, spec.ArmourPiercing.Value))
            {
                payload.ArmourPiercing = spec.ArmourPiercing.Value;
                changed++;
            }

            if (spec.ProjectilesPerShot.HasValue && payload.ProjectilesPerShot != spec.ProjectilesPerShot.Value)
            {
                payload.ProjectilesPerShot = spec.ProjectilesPerShot.Value;
                changed++;
            }

            if (spec.StopOnFirstHit.HasValue && payload.StopOnFirstHit != spec.StopOnFirstHit.Value)
            {
                payload.StopOnFirstHit = spec.StopOnFirstHit.Value;
                changed++;
            }

            if (spec.StopWhenNoRemainingDamage.HasValue
                && payload.StopWhenNoRemainingDamage != spec.StopWhenNoRemainingDamage.Value)
            {
                payload.StopWhenNoRemainingDamage = spec.StopWhenNoRemainingDamage.Value;
                changed++;
            }

            ViewElementDef view = weapon.ViewElementDef;
            if (view != null)
            {
                if (!string.IsNullOrEmpty(spec.DisplayNameKey)
                    && view.DisplayName1 != null
                    && view.DisplayName1.LocalizationKey != spec.DisplayNameKey)
                {
                    view.DisplayName1.LocalizationKey = spec.DisplayNameKey;
                    changed++;
                }

                if (!string.IsNullOrEmpty(spec.DescriptionKey)
                    && view.Description != null
                    && view.Description.LocalizationKey != spec.DescriptionKey)
                {
                    view.Description.LocalizationKey = spec.DescriptionKey;
                    changed++;
                }
            }
            else
            {
                Log.Error("Weapon '" + weapon.name + "' has no ViewElementDef.");
            }

            if (resolved.ResearchDef != null
                && spec.Research != null
                && !string.IsNullOrEmpty(spec.Research.CompleteKey))
            {
                LocalizedTextBind completeText = resolved.ResearchDef.CompleteText;
                if (completeText != null && completeText.LocalizationKey != spec.Research.CompleteKey)
                {
                    completeText.LocalizationKey = spec.Research.CompleteKey;
                    changed++;
                }
            }

            return changed;
        }

        private static ResolvedWeapon Resolve(
            DefRepository repo,
            SharedDamageKeywordsDataDef shared,
            WeaponSpec spec)
        {
            WeaponDef weapon = FindWeapon(repo, spec);
            if (weapon == null)
            {
                Log.Error("Could not find the ancient weapon def for '" + Describe(spec) + "'.");
                return null;
            }

            ResolvedWeapon resolved = new ResolvedWeapon
            {
                Spec = spec,
                Weapon = weapon,
            };

            if (spec.DamageKeywords != null)
            {
                List<ResolvedKeyword> resolvedKeywords = new List<ResolvedKeyword>();
                foreach (KeywordSpec keywordSpec in spec.DamageKeywords)
                {
                    if (keywordSpec == null)
                    {
                        continue;
                    }

                    DamageKeywordDef keywordDef = ResolveKeyword(repo, shared, keywordSpec);
                    if (keywordDef == null)
                    {
                        Log.Error("Unknown damage keyword '" + DescribeKeyword(keywordSpec) + "' on '"
                            + weapon.name + "'; that weapon was left unchanged.");
                        return null;
                    }

                    resolvedKeywords.Add(new ResolvedKeyword
                    {
                        Def = keywordDef,
                        Value = keywordSpec.Value,
                        Source = DescribeKeyword(keywordSpec),
                    });
                }

                resolved.Keywords = resolvedKeywords;
            }

            if (spec.Research != null && !string.IsNullOrEmpty(spec.Research.Def))
            {
                resolved.ResearchDef = FindDefByName<ResearchViewElementDef>(repo, spec.Research.Def);
                if (resolved.ResearchDef == null)
                {
                    Log.Error("Could not find research view def '" + spec.Research.Def + "' for '" + weapon.name + "'.");
                }
            }

            return resolved;
        }

        private static WeaponDef FindWeapon(DefRepository repo, WeaponSpec spec)
        {
            foreach (WeaponDef weapon in repo.GetAllDefs<WeaponDef>())
            {
                if (weapon == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(spec.Def)
                    && string.Equals(weapon.name, spec.Def, StringComparison.OrdinalIgnoreCase))
                {
                    return weapon;
                }

                if (GuidMatches(weapon, spec.Guid))
                {
                    return weapon;
                }
            }

            return null;
        }

        private static T FindDefByName<T>(DefRepository repo, string defName) where T : BaseDef
        {
            foreach (T def in repo.GetAllDefs<T>())
            {
                if (def != null && string.Equals(def.name, defName, StringComparison.OrdinalIgnoreCase))
                {
                    return def;
                }
            }

            return null;
        }

        private static DamageKeywordDef ResolveKeyword(
            DefRepository repo,
            SharedDamageKeywordsDataDef shared,
            KeywordSpec spec)
        {
            if (!string.IsNullOrEmpty(spec.Guid))
            {
                foreach (DamageKeywordDef keyword in repo.GetAllDefs<DamageKeywordDef>())
                {
                    if (GuidMatches(keyword, spec.Guid))
                    {
                        return keyword;
                    }
                }
            }

            if (string.IsNullOrEmpty(spec.Keyword))
            {
                return null;
            }

            DamageKeywordDef known = KnownKeyword(shared, spec.Keyword);
            if (known != null)
            {
                return known;
            }

            DamageKeywordDef byName = FindDefByName<DamageKeywordDef>(repo, spec.Keyword);
            if (byName != null)
            {
                return byName;
            }

            // Also accept the name without the usual "_DamageKeywordDataDef"
            // suffix, for example "Shredding" for "Shredding_DamageKeywordDataDef".
            const string suffix = "_DamageKeywordDataDef";
            if (!spec.Keyword.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return FindDefByName<DamageKeywordDef>(repo, spec.Keyword + suffix);
            }

            return null;
        }

        private static DamageKeywordDef KnownKeyword(SharedDamageKeywordsDataDef shared, string name)
        {
            switch (name.Trim().ToLowerInvariant())
            {
                case "damage":
                case "standard":
                case "ballistic":
                    return shared.DamageKeyword;
                case "blast":
                case "explosion":
                case "explosive":
                    return shared.BlastKeyword;
                case "shred":
                case "shredding":
                    return shared.ShreddingKeyword;
                case "pierce":
                case "piercing":
                case "armour piercing":
                case "armor piercing":
                    return shared.PiercingKeyword;
                case "shock":
                case "stun":
                    return shared.ShockKeyword;
                case "syphon":
                case "siphon":
                    return shared.SyphonKeyword;
                case "burn":
                case "burning":
                case "fire":
                    return shared.BurningKeyword;
                case "bleed":
                case "bleeding":
                    return shared.BleedingKeyword;
                case "psychic":
                case "psych":
                    return shared.PsychicKeyword;
                case "acid":
                case "corrosive":
                    return shared.AcidKeyword;
                case "poison":
                case "poisonous":
                    return shared.PoisonousKeyword;
                case "viral":
                case "virus":
                    return shared.ViralKeyword;
                case "sonic":
                case "sound":
                    return shared.SonicKeyword;
                case "paralysis":
                case "paralysing":
                case "paralyzing":
                    return shared.ParalysingKeyword;
                case "goo":
                    return shared.GooKeyword;
                case "mist":
                    return shared.MistKeyword;
                default:
                    return null;
            }
        }

        private static bool KeywordsEqual(List<DamageKeywordPair> current, List<ResolvedKeyword> desired)
        {
            if (current == null)
            {
                return desired.Count == 0;
            }

            if (current.Count != desired.Count)
            {
                return false;
            }

            for (int i = 0; i < current.Count; i++)
            {
                DamageKeywordPair pair = current[i];
                if (pair == null || pair.DamageKeywordDef != desired[i].Def)
                {
                    return false;
                }

                if (!NearlyEqual(pair.Value, desired[i].Value))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool NearlyEqual(float a, float b)
        {
            return Math.Abs(a - b) <= 0.0001f;
        }

        private static bool GuidMatches(BaseDef def, string guid)
        {
            if (def == null || string.IsNullOrEmpty(guid))
            {
                return false;
            }

            return string.Equals(NormalizeGuid(def.Guid), NormalizeGuid(guid), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeGuid(string guid)
        {
            return guid == null ? string.Empty : guid.Trim().Trim('{', '}');
        }

        private static string Describe(WeaponSpec spec)
        {
            if (!string.IsNullOrEmpty(spec.Def))
            {
                return spec.Def;
            }

            return string.IsNullOrEmpty(spec.Guid) ? "<no def or guid>" : spec.Guid;
        }

        private static string DescribeKeyword(KeywordSpec spec)
        {
            if (!string.IsNullOrEmpty(spec.Guid))
            {
                return spec.Guid;
            }

            return spec.Keyword ?? "<null>";
        }
    }
}
