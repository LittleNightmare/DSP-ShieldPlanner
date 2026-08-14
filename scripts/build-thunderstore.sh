#!/usr/bin/env bash
# 编译 + 组装 Thunderstore 可上传包（dist/DSPShieldPlanner/ + zip）
# 用法：bash scripts/build-thunderstore.sh
set -e
cd "$(dirname "$0")/.."

# 版本号单一来源：manifest.json（勿在此重复硬编码）
VER=$(sed -n 's/.*"version_number"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' manifest.json)
if [ -z "$VER" ]; then
  echo "错误：无法从 manifest.json 读取 version_number" >&2
  exit 1
fi

DIST="dist/DSPShieldPlanner"
PLUGINS="$DIST/BepInEx/plugins/DSP-ShieldPlanner"

echo "== 编译（Release）=="
dotnet build -c Release --no-incremental src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj

echo "== 组装包 dist/DSPShieldPlanner/（版本 $VER）=="
rm -rf "$DIST"
mkdir -p "$PLUGINS"
cp manifest.json icon.png README.md LICENSE "$DIST/"
cp src/DSP.ShieldPlanner/bin/Release/DSP.ShieldPlanner.dll "$PLUGINS/"
cp src/DSP.ShieldPlanner.Solver/bin/Release/netstandard2.0/DSP.ShieldPlanner.Solver.dll "$PLUGINS/"

echo "== 打包 =="
if command -v zip >/dev/null 2>&1; then
  (cd dist && zip -rq "DSPShieldPlanner-$VER.zip" DSPShieldPlanner)
  echo "== 完成：dist/DSPShieldPlanner-$VER.zip（上传 Thunderstore）=="
else
  echo "== 完成：dist/DSPShieldPlanner/（无 zip 命令，请用 Thunderstore CLI 或网页端打包上传）=="
fi
