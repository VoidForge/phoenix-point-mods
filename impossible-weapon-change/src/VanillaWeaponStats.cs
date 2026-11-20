using System.Collections.Generic;

namespace ImpossibleWeaponChange
{
    /// <summary>
    /// The vanilla stats of the six ancient-tech ("impossible") weapons.
    ///
    /// Damage and keyword values come from the official Phoenix Point wiki
    /// weapon tables (Berserker, Assault, Heavy, Sniper and Infiltrator
    /// weapons). The shred / piercing / stop-on-first-hit values that the wiki
    /// does not print come from TFTV 1.1.4.7's own vanilla-restore branch in
    /// DefModifying.NerfImpossibleWeapons. Mattock Shock is 440, the value that
    /// branch writes; the wiki page, last edited in 2023, lists 400.
    ///
    /// Vanilla mode uses this table, not ImpossibleWeapons.json, so editing the
    /// JSON can never change what Vanilla mode restores.
    /// </summary>
    internal static class VanillaWeaponStats
    {
        internal static List<WeaponSpec> Create()
        {
            return new List<WeaponSpec>
            {
                new WeaponSpec
                {
                    Def = "AC_Rebuke_WeaponDef",
                    Guid = "831be08f-d0d7-2764-4833-02ce83ff7277",
                    DamageKeywords = Keywords(
                        Keyword("Blast", 90f),
                        Keyword("Shredding", 30f)),
                    ArmourShred = 10f,
                    ArmourShredProbabilityPerc = 100,
                    DisplayNameKey = "KEY_AC_HEAVY_NAME",
                    DescriptionKey = "KEY_AC_HEAVY_DESCRIPTION",
                },
                new WeaponSpec
                {
                    Def = "AC_ShardGun_WeaponDef",
                    Guid = "1fd630cb-c45f-cf14-8a4e-095ee3c672d1",
                    DamageKeywords = Keywords(
                        Keyword("Damage", 25f),
                        Keyword("Piercing", 15f)),
                    ProjectilesPerShot = 15,
                    DisplayNameKey = "KEY_AC_SHOTGUN_NAME",
                    DescriptionKey = "KEY_AC_SHOTGUN_DESCRIPTION",
                    Research = new ResearchSpec
                    {
                        Def = "PX_ShardGun_ViewElementDef",
                        CompleteKey = "PX_SHARDGUN_RESEARCHDEF_COMPLETE",
                    },
                },
                new WeaponSpec
                {
                    Def = "AC_Mattock_WeaponDef",
                    Guid = "3489e0a7-2d5e-9704-0ada-ae332ebeed49",
                    DamageKeywords = Keywords(
                        Keyword("Damage", 220f),
                        Keyword("Shock", 440f)),
                    DisplayNameKey = "KEY_AC_MACE_NAME",
                    DescriptionKey = "KEY_AC_MACE_DESCRIPTION",
                },
                new WeaponSpec
                {
                    Def = "AC_Scorpion_WeaponDef",
                    Guid = "2cd06c4b-f1f5-a9b4-c9ff-afbad25be5d8",
                    DamageKeywords = Keywords(
                        Keyword("Damage", 180f),
                        Keyword("Piercing", 80f)),
                    ArmourPiercing = 50f,
                    StopOnFirstHit = true,
                    StopWhenNoRemainingDamage = true,
                    DisplayNameKey = "KEY_AC_SNIPER_NAME",
                    DescriptionKey = "KEY_AC_SNIPER_DESCRIPTION",
                    Research = new ResearchSpec
                    {
                        Def = "PX_Scorpion_ViewElementDef",
                        CompleteKey = "PX_SCORPION_RESEARCHDEF_COMPLETE",
                    },
                },
                new WeaponSpec
                {
                    Def = "AC_Scyther_WeaponDef",
                    Guid = "4d14021e-a8ce-7444-3a19-6f3dc9c44f8a",
                    DamageKeywords = Keywords(
                        Keyword("Damage", 300f),
                        Keyword("Shredding", 30f)),
                    ArmourShred = 10f,
                    ArmourShredProbabilityPerc = 0,
                    DisplayNameKey = "KEY_AC_SCYTHE_NAME",
                    DescriptionKey = "KEY_AC_SCYTHE_DESCRIPTION",
                    Research = new ResearchSpec
                    {
                        Def = "PX_Scyther_ViewElementDef",
                        CompleteKey = "PX_SCYTHER_RESEARCHDEF_COMPLETE",
                    },
                },
                new WeaponSpec
                {
                    Def = "AC_CrystalCrossbow_WeaponDef",
                    Guid = "b4eb6fad-62ad-fab4-ca2e-b2a906007dea",
                    DamageKeywords = Keywords(
                        Keyword("Damage", 60f),
                        Keyword("Piercing", 40f)),
                    DisplayNameKey = "KEY_AC_CROSSBOW_NAME",
                    DescriptionKey = "KEY_AC_CROSSBOW_DESCRIPTION",
                },
            };
        }

        private static KeywordSpec Keyword(string name, float value)
        {
            return new KeywordSpec { Keyword = name, Value = value };
        }

        private static List<KeywordSpec> Keywords(params KeywordSpec[] keywords)
        {
            return new List<KeywordSpec>(keywords);
        }
    }
}
