<!-- markdownlint-disable MD013 MD060 -->

# EXECUTABLE REGRESSION HARNESSES

## OVERVIEW

Tests are console executables, not xUnit/NUnit/MSTest projects. Exit codes and
printed checks are the automation contract.

## STRUCTURE

| Project | Role | Portability |
|---|---|---|
| `SolverTest/` | 12 deterministic solver scenarios | Portable with .NET 10 |
| `BpInspect/` | Game-parser blueprint structure inspector | Requires hardcoded local Steam DLLs |

## SOLVERTEST CONVENTIONS

- Add focused scenarios to `Program.cs`; name them consistently with the existing Chinese sequence.
- Use `Check(name, ok, detail)` and allow `Main` to return failure through `_fail`/`Environment.Exit`.
- Keep deterministic random seeds and actionable failure details.
- Recheck coverage with `SphereCoverSolver.Verify` on the independent 41000-point grid.
- Preserve performance coverage for 100k blocked points; do not silently widen its time budget.
- `SOLVER_DEBUG=1` runs `Debug_Disabled.DebugMain` instead of the regression scenarios.

## BPINSPECT CONVENTIONS

- Treat `BpInspect` as a manual oracle/inspection tool, not as a portable regression suite.
- `bp1_code.txt` lives beside its consumer and is the default community-blueprint fixture.
- Its `D:\Steam\...\Managed` references are machine-specific; do not make it a required repository gate.
- Inspection output is observational; do not present it as assertion coverage for mod placement paths.

## ANTI-PATTERNS

- Do not introduce a test-framework convention unless the harness is intentionally migrated as a whole.
- Do not weaken independent verification or delete a failing scenario to accept solver changes.
- Do not claim coverage for `Plugin`, `GameData`, or `Placement`; those paths require game-runtime QA.
- Do not commit generated test outputs or local game assemblies.

## COMMANDS

```bash
dotnet run --project tests/SolverTest -c Release
```

Success means all 12 scenarios print PASS and the process exits 0.
