#!/usr/bin/env bash
# 一键编译 + 部署到 r2modman profile（Windows git-bash）
set -e
cd "$(dirname "$0")/.."

PROFILE="${APPDATA}/r2modmanPlus-local/DysonSphereProgram/profiles/Default"
DEST="$PROFILE/BepInEx/plugins/DSP-ShieldPlanner"

echo "== 编译 =="
echo "== 构建（--no-incremental 强制全量，防 MSBuild 缓存陈旧产物） =="
dotnet build -c Release --no-incremental src/DSP.ShieldPlanner/DSP.ShieldPlanner.sln 2>/dev/null || \
dotnet build -c Release --no-incremental src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj
echo "== 部署到 $DEST =="
mkdir -p "$DEST"
cp src/DSP.ShieldPlanner/bin/Release/DSP.ShieldPlanner.dll "$DEST/"
cp src/DSP.ShieldPlanner.Solver/bin/Release/netstandard2.0/DSP.ShieldPlanner.Solver.dll "$DEST/"
ls -la "$DEST"
echo "== 完成。重启游戏（或重载 mod）生效。 =="
