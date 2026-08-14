<!-- markdownlint-disable MD013 -->

# PLACEMENT AND BLUEPRINTS

## OVERVIEW

Owns the main-thread orchestration after game-state reads: snapshot plain data,
run the pure solver, snap results to the planet grid, then place prebuilds or
construct the game-native global blueprint.

## WHERE TO LOOK

| Concern | Location | Contract |
| --- | --- | --- |
| Snapshot, solve, finalize | `ShieldPlannerRunner.cs` | Main/background/main boundary |
| Direct F10 placement | `PrebuildPlacer.cs` | Queues radial prebuilds |
| Shield model lookup | `ShieldModels.cs` | Existing entity first, proto fallback |
| F11 blueprint creation | `BlueprintBuilder.cs` | Calibrated seven-area layout |

## THREADING AND DATA FLOW

- `Snapshot` and `Finalize` run on the Unity main thread; `Compute` receives only
  `PlanSnapshot` and may run inside `Task.Run`.
- Keep `PlannerOptions`, `PlanSnapshot`, and solver results plain-data handoffs.
- Existing shields are both initial coverage and blocked points; never place a
  duplicate on the same location.
- Keep proto id `3008` in `ShieldPlannerRunner.ShieldProtoId`; placement and
  blueprint code reference that ownership boundary.

## DIRECT PLACEMENT

- Snap solver unit vectors through `GridSnapper`; its result must have length
  `planet.realRadius` before creating a prebuild.
- Orient shields with `Quaternion.FromToRotation(Vector3.up, radial)`.
- Preserve the fallback search: four rings at 0.5-degree increments, 12 bearings
  per ring, each candidate snapped back to the game grid.
- `ShieldModels.GetModelIndex` copies an existing shield model index when
  available and falls back to `ItemProto.ModelIndex`.
- Immediate fill ratio after F10 may be low while shields charge; F12 is the
  final measurement surface.

## BLUEPRINT INVARIANTS

- Preserve the seven-area latitude-layered template and calibrated
  `g=0.38` degrees/cell mapping as one coherent structure.
- `localOffset_z` is radial height and stays zero; latitude belongs in
  `localOffset_y` through the area anchor mapping.
- Northern high-latitude areas retain the calibrated 180-degree yaw.
- Multi-area blueprints inherit cursor longitude and cannot fill absolute-coordinate
  holes; existing-shield completion remains the F10 path.
- Reform rectangles remain empty for the global template; foundation placement
  is delegated to the game's native paste flow.
- F11 assumes an equatorial cursor and zero rotation. One oversized area is not
  a valid replacement for the calibrated template.

## ANTI-PATTERNS

- Do not call Unity, game pools, UI, logging objects, or blueprint APIs from
  `Compute` or another background thread.
- Do not bypass `GridSnapper`, use identity prebuild rotation, or hardcode a
  model index.
- Do not independently tune area dimensions, anchors, latitude bands, yaw, or
  `g`; reproduce calibration and update the mapping regression together.
- Do not add isolated guards for the deferred UI state-machine cases in
  `docs/TODO.md`.

## VALIDATION

```bash
dotnet build src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj -c Release
dotnet run --project tests/SolverTest -c Release
```

SolverTest covers geometry and mapping math only. Placement and paste behavior
still require in-game F10/F11/F12 verification.
