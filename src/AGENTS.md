<!-- markdownlint-disable MD013 MD060 -->

# MAINTAINED C# SOURCE

## OVERVIEW

`src/` contains two deliberately separated projects: a pure algorithm library
and the game-facing BepInEx mod. Dependency direction is Solver -> Mod only.

## STRUCTURE

| Project | Target | Responsibility |
|---|---|---|
| `DSP.ShieldPlanner.Solver/` | `netstandard2.0` | Pure sphere geometry, indexing, and cover search |
| `DSP.ShieldPlanner/` | `net472` | BepInEx entry, game-state reads, placement, blueprint creation |

## WHERE TO LOOK

| Change | Project |
|---|---|
| Algorithm, sampling, seeds, verification | `DSP.ShieldPlanner.Solver/` |
| Hotkeys, task lifecycle, logging | `DSP.ShieldPlanner/Plugin.cs` |
| Game API reads | `DSP.ShieldPlanner/GameData/` |
| Placement or blueprint writes | `DSP.ShieldPlanner/Placement/` |

## CONVENTIONS

- Keep the Solver project game-agnostic; the mod may reference Solver, never the reverse.
- Preserve file-scoped namespaces and nullable context declared by each project.
- Comments and user-visible log text are Chinese-first; prefix runtime logs with `[ShieldPlanner]`.
- Plain-data boundary types use public fields to match the existing snapshot/result style.
- Build the mod project to validate both projects because it has a `ProjectReference` to Solver.

## ANTI-PATTERNS

- Do not move Unity-compatible logic into Solver merely for reuse.
- Do not add local game DLLs or build outputs to source control.
- Do not introduce a shared abstraction unless both projects can honor Solver's zero-dependency contract.
- Do not assume C# LSP coverage is available; use codegraph plus the compiler for cross-project impact.
