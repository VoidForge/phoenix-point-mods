# Phoenix Point Mods

A monorepo for every Phoenix Point mod by the repository owner. 
Each mod is a top-level folder with its source, build script, `meta.json`, README and built assembly.

## Release status

This repository is a read-only release of a private working repository. 
Development continues in the private repository. Pull requests will not be accepted.

Each mod folder contains the built `.dll` and `.pdb`, so you can install a mod without building it.

## Mods

Version numbers match the `meta.json` in each mod folder at the time of this release. 
Open the mod README for behaviour, install notes and limits.

| Mod | Version | Description |
| --- | --- | --- |
| Better Missionary Center | 1.0.0 | Makes immigration into a haven with a missionary center depend on food supply. Three settings scale the result. |
| Impossible Weapon Change | 1.0.0 | Restores the original stats of the six ancient-tech weapons that TFTV changes. A dropdown selects the built-in vanilla values or a JSON table. |
| Manufacture Price Cache Fix | 1.1.0 | Rebuilds cached manufacture and scrap prices when another mod sets item costs at runtime. |
| Mist Repeller Fix | 1.0.0 | Clears mist at the start of the wearer's turn and within a frame after mist spawns in the repeller's radius, as well as on movement, including for TFTV's Aspida repeller. |
| Multi-Team Missions | 1.3.0 | Lets every aircraft at a mission site add soldiers to the deployment roster, merge tactical modules and add to capture capacity. |
| TFTV Vests Unlocked | 1.1.3 | Removes TFTV's torso mount requirements from infantry equipment and gives mutation body parts the mount slots of the armour they replace. |

## Install

1. Close Phoenix Point.
2. Copy the mod folder into `<Phoenix Point install>\Mods\`.
3. Start the game and enable the mod in the Mods menu.

The game reads `meta.json` and the assembly named in it. The `src` and `tests` folders do not affect loading.

Several mods change or extend TFTV behaviour. Read the mod README before you add one to an existing campaign.

The mods in this release were built against Phoenix Point 1.30.3. Compatibility notes for TFTV name TFTV 1.1.4.7.

## Build

Each mod folder has `build.ps1`. The script uses the newest installed .NET SDK and the Phoenix Point assemblies.

```powershell
pwsh -File <mod-folder>\build.ps1
```

If Phoenix Point is not at the default Steam path, pass `-GameDir`:

```powershell
pwsh -File <mod-folder>\build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
```

Some mods have test harnesses in `tests\`. The mod README gives the command.

## License

To the extent the Phoenix Point EULA and the law of each relevant jurisdiction permit, every mod in this release is released under the GNU Lesser General Public License, version 3.0 (LGPL-3.0). 
The license text is at <https://www.gnu.org/licenses/lgpl-3.0.html>.

This release grants no rights to Phoenix Point, its code or its assets. The game remains under its own EULA.

## Credits

All coding is done by DeepSeek V4.1 Flash 1017.

TFTV and the other mods named in the per-mod READMEs are the work of their authors.
