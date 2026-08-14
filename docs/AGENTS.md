<!-- markdownlint-disable MD013 MD060 -->

# DOCUMENTATION AND EVIDENCE

## OVERVIEW

`docs/` combines maintained Chinese design notes with generated decompiled game
source. Keep conclusions, provenance, and raw evidence clearly separated.

## WHERE TO LOOK

| Need | Location | Ownership |
|---|---|---|
| Current mechanism decisions and deferred work | `TODO.md` | Maintained |
| Distilled game API facts | `game-api-notes.md` | Maintained |
| Decompiled type list/workflow | `decompile_key_types.sh`, `decompiled/types.txt` | Maintained inputs |
| Exact game implementation evidence | `decompiled/*.decompiled.cs` | Generated, read-only |

## CONVENTIONS

- Write maintained documentation in Chinese and retain exact game symbol names in code formatting.
- Tag evidence as `[反编译]` for current local game assemblies and `[参考]` for third-party mod source.
- Record mechanism conclusions and user decisions with dates; distinguish facts, decisions, and TODOs.
- Link to relevant type/method names instead of copying large decompiled bodies into maintained notes.
- When game assemblies change, regenerate affected decompilations and then update distilled notes separately.

## ANTI-PATTERNS

- Do not hand-edit, reformat, rename, or "clean up" `decompiled/*.decompiled.cs`.
- Do not treat old code under ignored `reference/` as current game truth without decompiled confirmation.
- Do not promote prototype/calibration output to a fact without recording how it was reproduced.
- Do not recast documented game limitations as mod defects: multi-area longitude phase, rotation/high-latitude split, and reform incompatibility are confirmed mechanics.
- Do not run `decompile_key_types.sh` as routine docs validation; it reads a machine-specific Steam install and rewrites generated evidence.

## REGENERATION

`decompile_key_types.sh` expects `ilspycmd` and a game assembly at its hardcoded
`D:/Steam/.../Assembly-CSharp.dll` path. Review generated diffs as upstream game
changes, not as authored source edits.
