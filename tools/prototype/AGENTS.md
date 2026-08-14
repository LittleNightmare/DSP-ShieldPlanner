<!-- markdownlint-disable MD013 -->

# RESEARCH PROTOTYPES

## OVERVIEW

Exploratory Python and binary-analysis tools used to derive solver constants,
decode DSP blueprints, and preserve shader evidence. Production behavior lives
in C#; scripts here document or reproduce how it was chosen.

## WHERE TO LOOK

| Need | Location | Output |
| --- | --- | --- |
| Original sphere-cover experiment | `sphere_cover.py` | Console plan plus `cover.png` |
| Blueprint binary structure | `parse_bp.py` | Header, areas, buildings, reform data |
| Community-layout calibration | `calibrate_bp.py` | Latitude anchors and `g` fit |
| Generated blueprint inspection | `inspect_shields.py` | Shield area/offset listing |
| Reform encoding checks | `check_reform.py` | Decoded reform rectangles |
| Blueprint fixture generation | `gen_shield_blueprint.py` | DSP blueprint text |
| Coverage constant checks | `verify_294.py`, `verify_alpha38.py` | Numeric coverage reports |
| Seed diagnostics | `dbg_seeds.py` | Measured 20-seed coverage radius |
| Embedded reference blueprint | `parse_dsp2b_bp.py` | Decoded area layout |
| Shader extraction/disassembly | `extract_shader.py`, `dump_shader.py`, `disasm*.py` | Raw blobs and disassembly |

## CONVENTIONS

- Run scripts from `tools/prototype/` when they use sibling fixtures or outputs.
- Keep comments and diagnostic output Chinese-first; preserve exact DSP field names.
- Treat `sphere_cover.py` as algorithm provenance. Port accepted behavior to the
  zero-dependency C# solver and validate it in `tests/SolverTest`.
- Keep blueprint parsing aligned with the documented `BlueprintData.Import`
  binary format; marker `-102` includes content metadata.
- Record calibrated constants and their source fixture before changing C# values.
- Preserve raw `.dxbc`, `.bin`, disassembly, images, and calibration text when
  they are the reproducible evidence for a production decision.
- Keep `bp1_code.txt` synchronized with `tests/BpInspect/bp1_code.txt`; they are
  the same community-blueprint fixture used by two inspection paths.
- Cross-check `BlueprintBuilder`'s `generated_bp_coords.txt` export with the
  parser/calibration scripts before changing the seven-area C# mapping.

## DEPENDENCIES

- `sphere_cover.py` uses NumPy, SciPy, and Matplotlib with the non-interactive
  `Agg` backend.
- Calibration and verification scripts use NumPy; shader extraction uses UnityPy.
- DirectX shader disassembly scripts assume local Windows SDK or game tooling.
- `disasm3.py` is the latest D3DDisassemble experiment; the family requires
  Windows `d3dcompiler_47.dll`.
- The ignored `.venv/` is not reproducible or self-contained; confirm where
  NumPy, SciPy, Matplotlib, and UnityPy resolve before relying on it.

## ANTI-PATTERNS

- Do not import prototype Python or SciPy/NumPy behavior into production runtime.
- Do not present a generated plot or one-off numeric printout as a regression test.
- Do not commit new machine-specific absolute paths as reusable defaults.
- Treat the existing Steam and blueprint absolute paths as local fixtures.
- Do not overwrite provenance artifacts without retaining the input and command.
- Do not treat local Steam or blueprint paths in calibration scripts as portable.
- Do not edit C# constants from prototype output alone; cross-check docs and the
  executable solver harness.

## EXAMPLE COMMANDS

```bash
cd tools/prototype
python sphere_cover.py --mode full --samples 20000 --out cover.png
python parse_bp.py path/to/blueprint.txt
python verify_alpha38.py
```
