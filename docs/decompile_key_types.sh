#!/usr/bin/env bash
# 反编译 DSP 关键类型到 docs/decompiled/
set -e
cd /f/GitHub/DSP-ShieldPlanner/docs/decompiled
ASM="D:/Steam/steamapps/common/Dyson Sphere Program/DSPGAME_Data/Managed/Assembly-CSharp.dll"

for T in FieldGeneratorComponent DefenseSystem VeinData PlanetGrid; do
  echo "== decompile $T =="
  ilspycmd -t "$T" "$ASM" -o . 2>/dev/null || echo "  FAILED: $T"
done

echo "=== files ==="
ls *.cs

echo "=== _K usage ==="
grep -rn '"_K"' *.cs 2>/dev/null | head
