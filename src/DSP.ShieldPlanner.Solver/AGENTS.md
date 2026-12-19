<!-- markdownlint-disable MD013 MD060 -->

# SPHERE COVER SOLVER

## OVERVIEW

Pure `netstandard2.0` algorithm library. It must remain deterministic,
headless-testable, and free of Unity, game, BepInEx, and third-party dependencies.

## WHERE TO LOOK

| Concern | Location | Notes |
|---|---|---|
| Solve pipeline | `SphereCoverSolver.Solve` | SO(2) align, CELF greedy, local search, delete-test, fine-patch; keeps `SolveBruteForce` baseline |
| Coverage tracking | `SampleCoverTracker.cs` | Two-level CSR tracker + `CandidateHeap` for incremental gain & upper bounds |
| Candidate filtering | `SphereCoverSolver.BuildCandidates` | Equal-arc grid + adaptive buckets; keeps `BuildCandidatesBruteForce` baseline |
| Independent coverage check | `SphereCoverSolver.Verify` | Streaming Fibonacci check; keeps `VerifyBruteForce` baseline |
| Shader simulation & refinement | `ATFieldSim.cs` | Exact sequential `smax` pruning, prefix checkpointing, multi-order check; keeps `*BruteForce` baselines |
| Vector and spherical math | `SphereMath.cs` | Custom `SVec3`; radians internally |
| Known layouts | `Seeds.Seven/Eight/Twenty` | Calibrated starting configurations |
| Spatial acceleration | `SphereBucketIndex` | CSR 3D unit-sphere bins + AABB culling; keeps `*BruteForce` baselines |
| Regression scenarios | `tests/SolverTest/Program.cs` | Primary behavior contract (scenarios 1–20) |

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

All 20 scenarios must print PASS and return exit code 0 (including Scenario 20
optimized-vs-brute-force parity). Use `SOLVER_DEBUG=1` for the full
bucket-index vs brute-force check, and `SOLVER_BENCH=1` for the
optimized-vs-brute-force benchmark.
