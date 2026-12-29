# Moonsweepers Blueprints

Copy and paste whole factory sections in Moonsweepers. Select platforms, save them with everything standing on them (machines, power poles, belts) as a blueprint, and build the blueprint again anywhere on the moon.

The mod builds through the game's own build functions: every piece costs what it costs when you build it by hand, and the game's placement rules and snapping apply.

## Features

- Copy one or many platforms with everything on them, including the belts between the machines
- Select platforms by clicking, by drawing a box, or all connected platforms at once
- Name your blueprints and keep them in a library
- Hologram preview while placing, rotate with the mouse wheel
- Checks your money before building and shows the total cost
- Pieces out of your reach are built too, you do not have to walk around

## Requirements

| What | Version |
|---|---|
| Moonsweepers (Windows, Steam) | 1.1, tested with the December 2026 update |
| BepInEx | 6.0.0-be.791, IL2CPP x64 build |
| MoonSweepers BepInEx Patcher (MoonSweepers.ModEngine) | 1.0.2, from the game's Nexus Mods page |

Moonsweepers uses Unity 6 with IL2CPP. BepInEx alone cannot generate the interop assemblies for this game version, the MoonSweepers BepInEx Patcher does that. Without it the mod does not load.

## Installation

1. Back up your saves: `%USERPROFILE%\AppData\LocalLow\DragDropGames\MoonSweepers`.
2. Open the game folder: in Steam, right click Moonsweepers > Manage > Browse local files.
3. Install BepInEx 6.0.0-be.791 (IL2CPP, Windows x64) into the game folder. Downloads: <https://builds.bepinex.dev/projects/bepinex_be>.
4. Install the MoonSweepers BepInEx Patcher as described on its Nexus Mods page.
5. Start the game once and quit it. The first start takes longer, BepInEx creates `BepInEx\interop` and `BepInEx\config`.
6. Download `MoonsweepersBlueprints-<version>.zip` from the [Releases](../../releases) page and extract it into the game folder. The DLL ends up in `BepInEx\plugins\MoonsweepersBlueprints\`.
7. Start the game. In `BepInEx\LogOutput.log` you see `Loading [Moonsweepers Blueprints 1.0.0]`.

To uninstall, delete the folder `BepInEx\plugins\MoonsweepersBlueprints`.

## How to use

### Copy (Ctrl+C)

| Key | Function |
|---|---|
| Ctrl+C | start copying |
| Click | select or unselect the platform you aim at (aiming at a machine selects its platform) |
| Alt+click | add all platforms connected to the aimed one |
| Shift + hold left mouse and look around | draw a box on the ground, every platform inside is added |
| Delete | clear the selection |
| Ctrl+S | save: type a name, Enter saves, Esc goes back to the selection |
| Ctrl+C, right click or Esc | cancel |

The first platform you select is the anchor. When placing, the anchor follows your aim.

### Place (Ctrl+V)

| Key | Function |
|---|---|
| Ctrl+V | place the blueprint you saved last or chose in the library |
| Mouse wheel, comma, period | rotate |
| Click | build. You stay in place mode and can build the next copy right away |
| Right click or Esc | cancel, or stop a build in progress |

### Library (Ctrl+B)

| Key | Function |
|---|---|
| Ctrl+B | open or close the library |
| Mouse wheel or arrow keys | select a blueprint |
| Click or Enter | place the selected blueprint |
| F2 | rename |
| Delete, twice | delete |
| Right click or Esc | close |

While a blueprint mode is open, clicks, Enter and Escape only act on the mod: the building tool, chat and pause menu do not react.

### Blueprint files

Blueprints are saved as JSON in `BepInEx\config\Blueprints\`. You can back them up, rename them or share them with other players: copy the file into the same folder on their computer.

## Configuration

`BepInEx\config\juanpablosinso.moonsweepers.blueprints.cfg` is created on the first start.

| Setting | Default | Meaning |
|---|---|---|
| Hotkeys.Copy / Save / Paste / Library | cKey / sKey / vKey / bKey | keys used together with Ctrl (Unity Input System key names) |
| Hotkeys.RotateLeft / RotateRight | commaKey / periodKey | extra rotate keys |
| Placement.RotationStepDegrees | 90 | rotation per mouse wheel step |
| Placement.AimReach | 250 | how far you can aim, in metres |
| Placement.RectangleSelectRange | 150 | box selection ignores platforms farther away, in metres |
| Placement.MaxPreviewHolograms | 300 | larger blueprints only preview their platforms |
| Placement.BuildMillisecondsPerFrame | 8 | build speed versus frame rate |
| Placement.PositionTolerance | 0.6 | how far, in metres, the game may snap a piece away from the blueprint |
| Input.BlockGameInput | true | keep the game from reacting to the mod's keys and clicks |
| Debug.LogGameBuilds | false | write every build to the log, for bug reports |

## Limitations

- Machine settings (recipes) and the foundation style are not copied.
- Belts leading out of the selection are left out.
- Supports and catwalks are only copied when they stand on a selected platform.
- If the game refuses a piece (no money, blocked spot, uneven ground), the rest is still built. The log lists every skipped piece with the game's reason.
- Single player tested. Co-op is untested.

## Troubleshooting

- Nothing happens on Ctrl+C: check `BepInEx\LogOutput.log` for `Moonsweepers Blueprints` lines and errors.
- Pieces are missing after building: the log has a line per skipped piece, starting with `Done:`.
- After a game update the mod may need a new build. Delete `BepInEx\interop` once so the patcher recreates it, then check the log.

When you report a bug, set `Debug.LogGameBuilds` to `true`, reproduce the problem and attach `LogOutput.log` and the blueprint JSON.

## Building from source

Requirements: .NET SDK 6 or newer, the game with BepInEx and the patcher installed and started once.

```
dotnet build src/MoonsweepersBlueprints -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Moon Sweepers"
```

The project references the game's `BepInEx\core` and `BepInEx\interop` assemblies from `GameDir`. They are not part of this repository. `make run GAME_DIR="..."` builds and copies the DLL into the game.

### Code structure

| File | Purpose |
|---|---|
| `Plugin.cs` | entry point, configuration |
| `BlueprintController.cs` | modes, hotkeys, on-screen help |
| `SelectionTool.cs` | click, connected and box selection |
| `BlueprintCapture.cs` | selection > blueprint (support chain, belt ends via the game's port lookup, belt chains, calibration per kind) |
| `BlueprintPaste.cs` | blueprint > buildings via `PlanStructure` > `BeginStructureCheck` > `TryBuildStructure`, belts via `TryBuildConveyor(Route)` |
| `Blueprint.cs` | data model and JSON storage |
| `Library.cs`, `TextPrompt.cs` | blueprint list, name input |
| `Visuals.cs`, `Hud.cs` | outlines, holograms, on-screen text (uGUI and TextMeshPro, IMGUI is partly stripped from the game) |
| `Keys.cs`, `InputBlocker.cs` | hotkeys, blocking of game key bindings and the pause menu while a mode is open |
| `GameAccess.cs` | access to the game's world, builder and player |
| `GameBuildLogger.cs` | optional log of every build |

### Notes on game internals

- 0 means "no structure" and "no belt" in the game's build plans.
- Belts start at machine outputs and end at machine inputs (`MachineOutputAt`, `MachineInputAt`).
- The game refuses pieces far from the player ("Move closer to the build site"). The mod moves the player next to the piece for the duration of the build call.
- Player movement reads WASD directly. The game's `MoonInput.typing` flag stops it while a name is typed.

## Changelog

| Version | Changes |
|---|---|
| 1.0.0 | first public release: Ctrl+C/S/V/B controls, box selection, library, name input, belt chains, input blocking |

## License

MIT, see [LICENSE](LICENSE). Moonsweepers and its game files belong to their developers. This repository contains no game files.
