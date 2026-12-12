<!-- markdownlint-disable MD013 MD060 -->

<!-- markdownlint-disable MD013 MD060 -->

# PROJECT KNOWLEDGE BASE

**Generated:** 2026-08-09
**Commit:** 5e26d72
**Branch:** main

## OVERVIEW

DSP ShieldPlanner is a BepInEx 5 mod for Dyson Sphere Program. It snapshots the
current planet, solves a constrained spherical-cover problem off-thread, then
places shields or opens a game-native global blueprint on the main thread.

## STRUCTURE

```text
DSP.ShieldPlanner.sln        # root solution covering all four maintained projects
src/
  DSP.ShieldPlanner.Solver/  # netstandard2.0, pure zero-dependency algorithm
  DSP.ShieldPlanner/         # net472 BepInEx/Unity/game integration
tests/
  SolverTest/                # executable 19-scenario regression harness
  BpInspect/                 # machine-specific blueprint inspection utility
docs/
  decompiled/                # generated game-source evidence, not owned code
tools/prototype/             # Python research, calibration, and binary artifacts; local AGENTS.md
scripts/build-deploy.sh      # build and r2modman Default-profile deployment
scripts/build-thunderstore.sh # build and assemble dist/DSPShieldPlanner-<ver>.zip
.github/workflows/ci.yml     # push main / PR: version check + SolverTest + Release build
.github/workflows/release.yml # v* tag: test, package, GitHub Release, Thunderstore publish
nuget.config                 # nuget.org + nuget.bepinex.dev package sources
manifest.json                # Thunderstore metadata; single source of version_number
thunderstore.toml            # tcli config: namespace LittleNightmare, community, categories
lib/                         # ignored legacy BepInEx/Harmony DLLs; no longer needed for build
assemblies/                  # ignored local game DLLs; only needed to decompile game source
reference/                   # ignored third-party mod source used as evidence
```

## WHERE TO LOOK

| Task | Location | Notes |
|---|---|---|
| Runtime entry and hotkeys | `src/DSP.ShieldPlanner/Plugin.cs` | Ctrl+Shift+F9/F10/F11/F12 |
| Snapshot/compute/finalize flow | `src/DSP.ShieldPlanner/Placement/ShieldPlannerRunner.cs` | Main-thread boundary owner |
| Covering algorithm | `src/DSP.ShieldPlanner.Solver/SphereCoverSolver.cs` | Seed, repair, relax, greedy, delete-test |
| Geometry and spatial index | `src/DSP.ShieldPlanner.Solver/SphereMath.cs` | `SVec3`, Fibonacci grid, seeds, buckets |
| Game-state reads | `src/DSP.ShieldPlanner/GameData/` | Factory pools, AT field, grid snapping |
| Placement and blueprint writes | `src/DSP.ShieldPlanner/Placement/` | Prebuild and seven-area blueprint paths |
| Regression behavior | `tests/SolverTest/Program.cs` | Console assertions and exit code |
| Blueprint mechanism decisions | `docs/TODO.md` | Dated, reverse-engineered conclusions |
| Distilled game APIs | `docs/game-api-notes.md` | Marks reference vs decompiled evidence |
| Reproducible calibration | `tools/prototype/calibrate_bp.py` | Python research, not production source |
| CI & release automation | `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `thunderstore.toml` | Version gate, tests, GitHub Release, Thunderstore publish |
| Local packaging | `scripts/build-thunderstore.sh` | Builds `dist/DSPShieldPlanner-<ver>.zip`; version read from `manifest.json` |

## CODE MAP

| Symbol | Type | Location | Role |
|---|---|---|---|
| `Plugin.Update` | entry | `src/DSP.ShieldPlanner/Plugin.cs` | Dispatches hotkeys and lands completed tasks |
| `ShieldPlannerRunner.Snapshot` | boundary | `Placement/ShieldPlannerRunner.cs` | Copies Unity/game state into plain data |
| `ShieldPlannerRunner.Compute` | boundary | `Placement/ShieldPlannerRunner.cs` | Runs pure solving on a background task |
| `ShieldPlannerRunner.Finalize` | boundary | `Placement/ShieldPlannerRunner.cs` | Snaps and places results on the main thread |
| `SphereCoverSolver.Solve` | core | `src/DSP.ShieldPlanner.Solver/SphereCoverSolver.cs` | Main covering pipeline; called by mod and tests |
| `SphereBucketIndex` | core | `src/DSP.ShieldPlanner.Solver/SphereMath.cs` | Accelerates blocked-point and coverage queries |
| `BlueprintBuilder.Build` | integration | `Placement/BlueprintBuilder.cs` | Produces calibrated seven-area `BlueprintData` |
| `FactoryScanner` | integration | `GameData/FactoryScanner.cs` | Extracts occupied points from game pools |

## CONVENTIONS

- Contributor-facing docs, code comments, scenario names, and log text are Chinese-first.
- C# uses file-scoped namespaces, latest language version, and nullable enabled except in `BpInspect`.
- The solver depends only on the BCL. Game, Unity, and BepInEx types stay in the mod project.
- Unity/game objects are main-thread-only: `Snapshot` -> `Task.Run(Compute)` -> `Finalize`.
- Data handoff types use public fields (`PlannerOptions`, `PlanSnapshot`, `CoverResult`).
- Use `System.Math` in the solver and Unity `Mathf` in game-facing code.
- The root `DSP.ShieldPlanner.sln` organizes all maintained projects for Visual Studio browsing and building.
- There is CI and tag-driven release automation: `ci.yml` runs on `push main` / PR, `release.yml` on `v*` tags. There is no linter or test framework beyond the `SolverTest` console harness.
- Build dependencies come from NuGet (`nuget.config`: nuget.org + nuget.bepinex.dev), not from `lib/` or `assemblies/`.
- Community `DysonSphereProgram.GameLibs` is publicized: game members such as `ManualBehaviour._OnCreate/_OnInit/_OnOpen/_OnUpdate` are `public virtual`, so mod overrides must be `public override` (not `protected`).

## ANTI-PATTERNS (THIS PROJECT)

- Do not edit or reformat `docs/decompiled/*.decompiled.cs`; regenerate with the decompile script.
- Do not treat `reference/`, `assemblies/`, or `lib/` as maintained source.
- Do not let ignored `.venv`, build output, `.omo`, or nested reference repositories drive code maps.
- Do not touch Unity APIs from `ShieldPlannerRunner.Compute` or another background thread.
- Do not add speculative runtime guards for the deferred UI/state-machine cases listed in `docs/TODO.md`.
- Do not deploy during validation; `scripts/build-deploy.sh` copies outside the repository.

## UNIQUE STYLES

- `SVec3` intentionally replaces `System.Numerics` to keep the solver distributable and dependency-free.
- Full-shield alpha is derived from game geometry/runtime data; `38.05` degrees is a calibrated 400 m value.
- Existing-shield hole filling uses absolute-coordinate F10 placement; F11 is for new global layouts.
- F11 blueprints inherit the game's cursor longitude and require equatorial, zero-rotation paste posture.
- Prototype scripts and raw shader/blueprint artifacts preserve research provenance; C# is production truth.

## RELEASE

Bump and keep these four in sync before tagging (CI fails on any mismatch):

| File | Field |
|---|---|
| `manifest.json` | `version_number` |
| `src/DSP.ShieldPlanner/Plugin.cs` | `PLUGIN_VERSION` |
| `thunderstore.toml` | `versionNumber` |
| `CHANGELOG.md` | `## X.Y.Z` section (auto-extracted into the GitHub Release body) |

Push order matters: push `main` first, then create and push the tag as a
separate push. Combining branch and tag in one `git push` can leave GitHub
Actions without a `release.yml` run.

```bash
git add -A
git commit -m "chore: release vX.Y.Z"
git push origin main
git tag vX.Y.Z
git push origin vX.Y.Z
```

`release.yml` then validates versions, runs `SolverTest`, builds and packages
`dist/DSPShieldPlanner-X.Y.Z.zip` via `scripts/build-thunderstore.sh`, creates
the GitHub Release, and publishes to Thunderstore
(`LittleNightmare/DSPShieldPlanner`) with `tcli publish --file` when the
`TCLI_AUTH_TOKEN` repository secret is configured (otherwise that step is
skipped). Never publish from an uncommitted working tree.

## COMMANDS

```bash
dotnet build DSP.ShieldPlanner.sln -c Release   # 整个解决方案（四项目）
dotnet build src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj -c Release
dotnet run --project tests/SolverTest -c Release
bash scripts/build-deploy.sh  # external deploy; close the game first
bash scripts/build-thunderstore.sh  # local package: dist/DSPShieldPlanner-<ver>.zip
```

## NOTES

- Build dependencies (`DysonSphereProgram.GameLibs`, `BepInEx.Core`, `UnityEngine.Modules`, `DysonSphereProgram.Modding.CommonAPI`) restore automatically from NuGet via `nuget.config`, compile-time only; nothing game-related is copied into `bin/Release` or shipped. Local `assemblies/` DLLs are only needed to decompile game source.
- `build-thunderstore.sh` needs `python` (optional description check), `sed`, and `zip`/`pwsh`; on Windows use Git Bash (`C:\Program Files\Git\bin\bash.exe`), plain `bash` may resolve to WSL.
- `SolverTest` targets .NET 10. `SOLVER_DEBUG=1` switches to its bucket-index debug harness.
- `BpInspect` is not a portable test: its project references a hardcoded `D:\Steam\...\Managed` path.
- `scripts/build-deploy.sh` deliberately skips the root solution (would drag in machine-specific `BpInspect`) and builds the mod project directly.
- Codegraph includes large reference/decompiled corpora; scope queries to tracked maintained code.
