#!/usr/bin/env python3
"""Checks that ImpossibleWeapons.json still contains the shipped vanilla values."""

import json
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXPECTED = {
    "AC_Rebuke_WeaponDef": {
        "guid": "831be08f-d0d7-2764-4833-02ce83ff7277",
        "keywords": [("Blast", 90.0), ("Shredding", 30.0)],
        "armourShred": 10.0,
        "armourShredProbabilityPerc": 100,
        "displayNameKey": "KEY_AC_HEAVY_NAME",
        "descriptionKey": "KEY_AC_HEAVY_DESCRIPTION",
    },
    "AC_ShardGun_WeaponDef": {
        "guid": "1fd630cb-c45f-cf14-8a4e-095ee3c672d1",
        "keywords": [("Damage", 25.0), ("Piercing", 15.0)],
        "projectilesPerShot": 15,
        "displayNameKey": "KEY_AC_SHOTGUN_NAME",
        "descriptionKey": "KEY_AC_SHOTGUN_DESCRIPTION",
        "research": ("PX_ShardGun_ViewElementDef", "PX_SHARDGUN_RESEARCHDEF_COMPLETE"),
    },
    "AC_Mattock_WeaponDef": {
        "guid": "3489e0a7-2d5e-9704-0ada-ae332ebeed49",
        "keywords": [("Damage", 220.0), ("Shock", 440.0)],
        "displayNameKey": "KEY_AC_MACE_NAME",
        "descriptionKey": "KEY_AC_MACE_DESCRIPTION",
    },
    "AC_Scorpion_WeaponDef": {
        "guid": "2cd06c4b-f1f5-a9b4-c9ff-afbad25be5d8",
        "keywords": [("Damage", 180.0), ("Piercing", 80.0)],
        "armourPiercing": 50.0,
        "stopOnFirstHit": True,
        "stopWhenNoRemainingDamage": True,
        "displayNameKey": "KEY_AC_SNIPER_NAME",
        "descriptionKey": "KEY_AC_SNIPER_DESCRIPTION",
        "research": ("PX_Scorpion_ViewElementDef", "PX_SCORPION_RESEARCHDEF_COMPLETE"),
    },
    "AC_Scyther_WeaponDef": {
        "guid": "4d14021e-a8ce-7444-3a19-6f3dc9c44f8a",
        "keywords": [("Damage", 300.0), ("Shredding", 30.0)],
        "armourShred": 10.0,
        "armourShredProbabilityPerc": 0,
        "displayNameKey": "KEY_AC_SCYTHE_NAME",
        "descriptionKey": "KEY_AC_SCYTHE_DESCRIPTION",
        "research": ("PX_Scyther_ViewElementDef", "PX_SCYTHER_RESEARCHDEF_COMPLETE"),
    },
    "AC_CrystalCrossbow_WeaponDef": {
        "guid": "b4eb6fad-62ad-fab4-ca2e-b2a906007dea",
        "keywords": [("Damage", 60.0), ("Piercing", 40.0)],
        "displayNameKey": "KEY_AC_CROSSBOW_NAME",
        "descriptionKey": "KEY_AC_CROSSBOW_DESCRIPTION",
    },
}


def fail(message):
    print("FAIL: " + message)
    return 1


def main():
    data = json.loads((ROOT / "ImpossibleWeapons.json").read_text(encoding="utf-8"))
    if data.get("schemaVersion") != 1:
        return fail("schemaVersion is not 1")

    weapons = data.get("weapons", [])
    by_def = {w.get("def"): w for w in weapons}
    if len(weapons) != len(EXPECTED) or set(by_def) != set(EXPECTED):
        return fail("weapon def list differs: " + repr(sorted(by_def)))

    for def_name, expected in EXPECTED.items():
        spec = by_def[def_name]
        if spec.get("guid", "").lower() != expected["guid"]:
            return fail(def_name + " guid")

        keywords = spec.get("damageKeywords")
        if keywords is None:
            return fail(def_name + " has no damageKeywords")
        actual = [(k.get("keyword"), float(k.get("value"))) for k in keywords]
        if actual != expected["keywords"]:
            return fail(def_name + " keywords " + repr(actual))

        for field in (
            "armourShred",
            "armourShredProbabilityPerc",
            "armourPiercing",
            "projectilesPerShot",
            "stopOnFirstHit",
            "stopWhenNoRemainingDamage",
            "displayNameKey",
            "descriptionKey",
        ):
            if field in expected and spec.get(field) != expected[field]:
                return fail(def_name + " " + field + " is " + repr(spec.get(field)))

        if "research" in expected:
            research = spec.get("research") or {}
            actual_research = (research.get("def"), research.get("completeKey"))
            if actual_research != expected["research"]:
                return fail(def_name + " research " + repr(actual_research))

    print("OK: 6 ancient weapons, vanilla values present")
    return 0


if __name__ == "__main__":
    sys.exit(main())
