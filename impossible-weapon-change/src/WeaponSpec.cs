using System.Collections.Generic;
using Newtonsoft.Json;
using PhoenixPoint.Common.UI;
using PhoenixPoint.Tactical.Entities.DamageKeywords;
using PhoenixPoint.Tactical.Entities.Weapons;

namespace ImpossibleWeaponChange
{
    /// <summary>
    /// Root of ImpossibleWeapons.json.
    /// </summary>
    public sealed class WeaponFile
    {
        [JsonProperty("schemaVersion")]
        public int SchemaVersion;

        [JsonProperty("weapons")]
        public List<WeaponSpec> Weapons;
    }

    /// <summary>
    /// One ancient-tech weapon. A missing property leaves the corresponding
    /// field alone; a present property overwrites it.
    /// </summary>
    public sealed class WeaponSpec
    {
        [JsonProperty("def")]
        public string Def;

        [JsonProperty("guid")]
        public string Guid;

        /// <summary>
        /// Replaces the whole DamageKeywords list when present. Use an empty
        /// array to remove every keyword.
        /// </summary>
        [JsonProperty("damageKeywords")]
        public List<KeywordSpec> DamageKeywords;

        [JsonProperty("armourShred")]
        public float? ArmourShred;

        [JsonProperty("armourShredProbabilityPerc")]
        public int? ArmourShredProbabilityPerc;

        [JsonProperty("armourPiercing")]
        public float? ArmourPiercing;

        [JsonProperty("projectilesPerShot")]
        public int? ProjectilesPerShot;

        [JsonProperty("stopOnFirstHit")]
        public bool? StopOnFirstHit;

        [JsonProperty("stopWhenNoRemainingDamage")]
        public bool? StopWhenNoRemainingDamage;

        [JsonProperty("displayNameKey")]
        public string DisplayNameKey;

        [JsonProperty("descriptionKey")]
        public string DescriptionKey;

        [JsonProperty("research")]
        public ResearchSpec Research;
    }

    public sealed class KeywordSpec
    {
        /// <summary>
        /// SharedDamageKeywords name such as Damage, Blast, Shredding,
        /// Piercing, Shock, Bleeding, Burning or Psychic, or a def name /
        /// GUID when "guid" is used instead.
        /// </summary>
        [JsonProperty("keyword")]
        public string Keyword;

        [JsonProperty("guid")]
        public string Guid;

        [JsonProperty("value")]
        public float Value;
    }

    public sealed class ResearchSpec
    {
        [JsonProperty("def")]
        public string Def;

        [JsonProperty("completeKey")]
        public string CompleteKey;
    }

    internal sealed class ResolvedKeyword
    {
        internal DamageKeywordDef Def;
        internal float Value;
        internal string Source;
    }

    internal sealed class ResolvedWeapon
    {
        internal WeaponSpec Spec;
        internal WeaponDef Weapon;
        internal List<ResolvedKeyword> Keywords;
        internal ResearchViewElementDef ResearchDef;
    }
}
