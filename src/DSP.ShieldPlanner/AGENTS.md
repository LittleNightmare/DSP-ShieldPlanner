<!-- markdownlint-disable MD013 MD060 -->

# GAME-FACING MOD

## OVERVIEW

`net472` BepInEx plugin that owns Unity/game interaction. It snapshots game
state, delegates pure work to Solver, then performs placement or blueprint UI
actions on the main thread.

## STRUCTURE

```text
Plugin.cs       # BepInEx entry, hotkeys, task lifecycle, diagnostics
GameData/       # read-only adapters over factory, grid, and shield state
Placement/      # orchestration, prebuilds, blueprint generation; local AGENTS.md
```

## WHERE TO LOOK

| Concern | Location |
|---|---|
| Hotkeys and task lifecycle | `Plugin.cs` |
| Entity/prebuild/vein scanning | `GameData/FactoryScanner.cs` |
| Official fill ratio and alpha | `GameData/ShieldInfo.cs` |
| Grid coordinate conversion | `GameData/GridSnapper.cs` |
| Placement and blueprint flow | `Placement/AGENTS.md` |
| Reverse-engineered constraints | `docs/TODO.md`, `docs/game-api-notes.md` |

## CONVENTIONS

- Unity/game APIs stay on the main thread. `Compute` accepts only `PlanSnapshot` plain data.
- Read game state in `GameData`; mutate placement/blueprint state in `Placement`.
- `GridSnapper` must multiply `SnapTo`'s unit vector by `planet.realRadius`.
- Validate runtime behavior in-game when changing game-coupled paths; SolverTest does not cover them.

## GAMEDATA INVARIANTS

- Pool scans retain cursor bounds and validity checks before reading positions.
- `ShieldInfo` reads `_K` and `globeFillRatio` from runtime game state; do not replace them with guesses.
- New game API assumptions require evidence in `docs/game-api-notes.md`.

## ANTI-PATTERNS

- Do not call `GameMain`, `PlanetFactory`, `PlanetGrid`, materials, or UI from a background task.
- Do not add isolated edge-case guards that conflict with the deferred UI state-machine decision in `docs/TODO.md`.
- Do not infer game behavior when `docs/decompiled/` or `docs/game-api-notes.md` can provide evidence.

## VALIDATION

```bash
dotnet build src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj -c Release
```

The build requires local `assemblies/Assembly-CSharp.dll`; deployment is a
separate external action and is not part of routine validation.
