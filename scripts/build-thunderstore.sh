#!/usr/bin/env bash
# 编译 + 组装 Thunderstore / r2modman 可上传包（dist/DSPShieldPlanner/ + dist/DSPShieldPlanner-<版本>.zip）
# 用法：bash scripts/build-thunderstore.sh
set -e
cd "$(dirname "$0")/.."

# 版本号单一来源：manifest.json（勿在此重复硬编码）
VER=$(sed -n 's/.*"version_number"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' manifest.json)
if [ -z "$VER" ]; then
  echo "错误：无法从 manifest.json 读取 version_number" >&2
  exit 1
fi

CODE_VER=$(sed -n 's/.*PLUGIN_VERSION[[:space:]]*=[[:space:]]*"\([^"]*\)".*/\1/p' src/DSP.ShieldPlanner/Plugin.cs)
if [ "$VER" != "$CODE_VER" ]; then
  echo "错误：manifest.json ($VER) 与 Plugin.cs PLUGIN_VERSION ($CODE_VER) 版本号不一致" >&2
  exit 1
fi

if command -v python >/dev/null 2>&1; then
  python -c "import json,sys; d=json.load(open('manifest.json',encoding='utf-8')); desc=d['description']; assert '\n' not in desc and len(desc)<=250, f'description 过长或含换行: {len(desc)}'"
fi

DIST="dist/DSPShieldPlanner"
PLUGINS="$DIST/plugins"
OUT_ZIP="dist/DSPShieldPlanner-$VER.zip"

echo "== 编译（Release）=="
dotnet build -c Release --no-incremental src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj

echo "== 组装包 $DIST/（版本 $VER）=="
rm -rf "$DIST" "$OUT_ZIP"
mkdir -p "$PLUGINS"
cp manifest.json icon.png README.md CHANGELOG.md LICENSE "$DIST/"
cp src/DSP.ShieldPlanner/bin/Release/DSP.ShieldPlanner.dll "$PLUGINS/"
cp src/DSP.ShieldPlanner.Solver/bin/Release/netstandard2.0/DSP.ShieldPlanner.Solver.dll "$PLUGINS/"

echo "== 打包（根目录结构：manifest.json + plugins/）=="
if command -v zip >/dev/null 2>&1; then
  (cd "$DIST" && zip -rq "../DSPShieldPlanner-$VER.zip" .)
elif command -v pwsh >/dev/null 2>&1; then
  pwsh -NoProfile -Command "Compress-Archive -Path '$DIST/*' -DestinationPath '$OUT_ZIP' -Force"
elif command -v powershell.exe >/dev/null 2>&1; then
  powershell.exe -NoProfile -Command "Compress-Archive -Path '$DIST/*' -DestinationPath '$OUT_ZIP' -Force"
else
  echo "错误：未找到 zip / pwsh / powershell.exe，无法生成 zip" >&2
  exit 1
fi

echo "== 完成：$OUT_ZIP（可直接用 r2modman Import local mod 验证或上传 Thunderstore）=="
