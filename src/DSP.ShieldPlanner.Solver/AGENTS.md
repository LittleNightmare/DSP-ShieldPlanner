<!-- markdownlint-disable MD013 MD060 -->

# SPHERE COVER SOLVER

## OVERVIEW

Pure `netstandard2.0` algorithm library. It must remain deterministic,
headless-testable, and free of Unity, game, BepInEx, and third-party dependencies.

## WHERE TO LOOK

| Concern | Location | Notes |
|---|---|---|
| Solve pipeline | `SphereCoverSolver.Solve` | Seed, repair, relax, greedy, delete-test |
| Candidate filtering | `SphereCoverSolver.BuildCandidates` | Uses blocked-point buckets |
| Independent coverage check | `SphereCoverSolver.Verify` | Safety check on a separate sample grid |
| Vector and spherical math | `SphereMath.cs` | Custom `SVec3`; radians internally |
| Known layouts | `Seeds.Seven/Eight/Twenty` | Calibrated starting configurations |
| Spatial acceleration | `SphereBucketIndex` | 3D unit-sphere bins and range queries |
| Regression scenarios | `tests/SolverTest/Program.cs` | Primary behavior contract |

## CONVENTIONS

- Use `SVec3`; `System.Numerics` is explicitly forbidden by the distribution contract.
- Use `System.Math`, not Unity `Mathf` or Unity vector/quaternion types.
- Keep results deterministic: preserve fixed seeds, stable ordering, and explicit tolerances.
- Express angular coverage through chord-distance helpers rather than repeated ad hoc conversions.
- Verify proposed changes on an independent sample grid, not only the optimization candidates.
- Preserve performance behavior for the 100k-blocked-point scenario; bucket queries are intentional.

## ANTI-PATTERNS

- Do not reference the mod project, game assemblies, Unity, BepInEx, SciPy, or another package.
- Do not replace `SphereBucketIndex` with an all-pairs scan in hot paths.
- Do not tune `38.05`/seed constants without updating provenance and regression scenarios.
- Do not relax the 99.9% verification threshold merely to accept a new layout.
- Do not add nondeterministic randomness or time-dependent stopping criteria.

## VALIDATION

```bash
dotnet run --project tests/SolverTest -c Release
```

All 12 scenarios must print PASS and return exit code 0. Use
`SOLVER_DEBUG=1` only for the separate bucket-index diagnostic path.
