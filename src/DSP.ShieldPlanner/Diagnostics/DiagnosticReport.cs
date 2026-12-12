using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BepInEx;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Placement;
using DSP.ShieldPlanner.Solver;
using UnityEngine;

namespace DSP.ShieldPlanner.Diagnostics;

/// <summary>最近一次同星求解记录（仅在 DebugRecord 开启时记录，用于诊断报告对比与完整包复现）。</summary>
internal sealed class LastSolveRecord
{
    public PlanetData? Planet;
    public string ActionName = "";
    public bool FullShield;
    public double Alpha;
    public double ElapsedSec;
    public int CandidateCount;
    public int ExistingCount;
    public int PlanACount;
    public int AddedCount;
    public int PrunedCount;
    public int FinalNewCount;
    public double PredictedFill;
    public double PredictedDef;
    public int PlacedOk;
    public int PlacedFail;
    public int WaterCount;
    public bool HasPlacement;
    public SVec3[] ExistingDirs = Array.Empty<SVec3>(); // Game Y-up 单位向量
    public List<SVec3> NewDirs = new();                 // Game Y-up 单位向量
}

/// <summary>诊断/导出输出结果。</summary>
internal sealed class DiagnosticResult
{
    public string Summary = "";
    public string? SavedPath;
    public bool CopiedToClipboard;
    public int ByteSize;
}

/// <summary>
/// 三档诊断与排障导出器：
/// 1. RunLightDiagnostic：日常轻量诊断（不扫全星禁点、不改剪贴板、不落盘）；
/// 2. CopyCompactSummary：仅写入系统剪贴板（约 1.5~3 KB 紧凑 Markdown，方便直接贴入 GitHub Issue）；
/// 3. ExportFullBundle：仅写入单个 .zip 文件（report.md + snapshot.json.gz，不改动剪贴板）。
/// </summary>
internal static class DiagnosticReportBuilder
{
    private const int MaxRetainedBundles = 10;

    private readonly struct GapInfo
    {
        public readonly double Lat;
        public readonly double Lon;
        public readonly SVec3 Dir;
        public readonly float FillVal;
        public readonly float DefVal;

        public GapInfo(double lat, double lon, SVec3 dir, float fillVal, float defVal)
        {
            Lat = lat;
            Lon = lon;
            Dir = dir;
            FillVal = fillVal;
            DefVal = defVal;
        }
    }

    private sealed class DiagSnapshotContext
    {
        public PlanetData Planet = null!;
        public PlanetATField? Atf;
        public int ActiveCount;
        public int EntityShields;
        public int PrebuildShields;
        public int WeakTowerCount;
        public long Energy;
        public long EnergyMax;
        public string Stage = "";
        public string StageShort = "";
        public double Fill;
        public double DefCov;
        public double? EstAlpha;
        public float K;
        public float SimK;
        public float SimR;
        public double? DeltaAlpha;
        public int DeltaAdded;
        public double DeltaPerTower;
        public List<SVec3> TowerDirs = new();
        public List<float> TowerStrengths = new();
        public bool HasGameMesh;
        public int RawMeshCount;
        public SVec3[] MeshVerts = Array.Empty<SVec3>();
        public SimReport? SimReport;
    }

    /// <summary>估算当前星球完整复现包（.zip）体积（KB），用于面板按钮实时提示。</summary>
    public static int EstimateFullBundleKB(PlanetData? planet)
    {
        if (planet == null || planet.factory == null) return 0;
        var f = planet.factory;
        int estPoints = Math.Max(0, f.entityCursor) + Math.Max(0, f.prebuildCursor) + Math.Max(0, f.veinCursor);
        int kb = (estPoints * 6 + 18000) / 1024;
        return Math.Max(8, kb);
    }

    /// <summary>日常轻量诊断：只读官方指标 + 单次仿真校核，不改剪贴板，不落盘，不扫禁点。</summary>
    public static DiagnosticResult RunLightDiagnostic(
        PlanetData planet,
        PlanetATField? atf,
        ref double lastFill,
        ref int lastCount)
    {
        var ctx = CollectBasicContext(planet, atf, runEval: true, ref lastFill, ref lastCount);
        string prebuildTip = ctx.PrebuildShields > 0 ? $" (+{ctx.PrebuildShields} 预建)" : "";
        string simTip = ctx.SimReport != null
            ? $"（仿真 {(PluginConfig.FullShield.Value ? ctx.SimReport.FillRatio : ctx.SimReport.DefenceRatio) * 100:F2}%）"
            : "";

        string summary = ctx.ActiveCount <= 0
            ? $"诊断：0 生效塔{prebuildTip} | 满盾 {ctx.Fill * 100:F2}% | 防降落 {ctx.DefCov * 100:F2}%"
            : $"诊断：{ctx.ActiveCount} 塔{prebuildTip} | 满盾 {ctx.Fill * 100:F2}% | 防降落 {ctx.DefCov * 100:F2}% [{ctx.StageShort}]{simTip}";

        Plugin.Log.LogInfo($"[ShieldPlanner] {summary} | 能量 {ctx.Energy / 1e9:F2}/{ctx.EnergyMax / 1e9:F2}GJ [{ctx.Stage}] | _K={ctx.K:F4}");
        if (ctx.DeltaAlpha.HasValue)
            Plugin.Log.LogInfo($"[ShieldPlanner] 差值反推（+{ctx.DeltaAdded} 塔，单塔净完整度 {ctx.DeltaPerTower * 100:F3}%）→ 等效 α ≈ {ctx.DeltaAlpha.Value:F2}°");
        else if (ctx.EstAlpha.HasValue && ctx.ActiveCount <= 2 && ctx.DefCov < 0.9)
            Plugin.Log.LogInfo($"[ShieldPlanner] 单塔参考（防降落口径反推）：α ≈ {ctx.EstAlpha.Value:F1}°");

        return new DiagnosticResult { Summary = summary };
    }

    /// <summary>紧凑排障摘要：生成约 1.5~3 KB Markdown，仅写入剪贴板（不写磁盘）。</summary>
    public static DiagnosticResult CopyCompactSummary(
        PlanetData planet,
        PlanetATField? atf,
        LastSolveRecord? lastSolve,
        ref double lastFill,
        ref int lastCount)
    {
        var ctx = CollectBasicContext(planet, atf, runEval: true, ref lastFill, ref lastCount);
        ScanBlockedAndIndices(planet, out var buildingDirs, out var veinDirs, out var buildingIdx, out var veinIdx);
        string markdown = BuildCompactMarkdown(ctx, lastSolve, buildingDirs, veinDirs, buildingIdx, veinIdx);
        int byteSize = Encoding.UTF8.GetByteCount(markdown);

        bool copied = false;
        try
        {
            GUIUtility.systemCopyBuffer = markdown;
            copied = true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 复制诊断摘要到剪贴板失败: {ex.Message}");
        }

        string kbText = FormatSize(byteSize);
        string summary = copied
            ? $"紧凑摘要已复制到剪贴板（{kbText}，可直接 Ctrl+V 贴入 Issue）"
            : $"复制剪贴板失败（请查看 BepInEx 日志）";

        Plugin.Log.LogInfo($"[ShieldPlanner] {summary}");
        return new DiagnosticResult
        {
            Summary = summary,
            CopiedToClipboard = copied,
            ByteSize = byteSize,
        };
    }

    /// <summary>完整复现包：导出单个 .zip（report.md + snapshot.json.gz），仅落盘，不修改剪贴板。</summary>
    public static DiagnosticResult ExportFullBundle(
        PlanetData planet,
        PlanetATField? atf,
        LastSolveRecord? lastSolve,
        ref double lastFill,
        ref int lastCount)
    {
        var ctx = CollectBasicContext(planet, atf, runEval: true, ref lastFill, ref lastCount);
        ScanBlockedAndIndices(planet, out var buildingDirs, out var veinDirs, out var buildingIdx, out var veinIdx);
        string reportMd = BuildCompactMarkdown(ctx, lastSolve, buildingDirs, veinDirs, buildingIdx, veinIdx);
        byte[] reportBytes = Encoding.UTF8.GetBytes(reportMd);
        byte[] snapshotGzBytes = GzipCompress(Encoding.UTF8.GetBytes(BuildSnapshotJson(ctx, lastSolve, buildingDirs, veinDirs)));

        string? savedPath = SaveBundleToDisk(reportBytes, snapshotGzBytes, out int zipBytes);
        string sizeText = FormatSize(zipBytes);
        string summary = savedPath != null
            ? $"完整排障包已导出（{sizeText}，未改动剪贴板），路径见日志"
            : "完整排障包导出失败（请查看 BepInEx 日志）";

        if (savedPath != null)
            Plugin.Log.LogInfo($"[ShieldPlanner] 完整排障包已导出（{sizeText}，含 report.md + snapshot.json.gz）：{savedPath}");

        return new DiagnosticResult
        {
            Summary = summary,
            SavedPath = savedPath,
            CopiedToClipboard = false,
            ByteSize = zipBytes,
        };
    }

    private static DiagSnapshotContext CollectBasicContext(
        PlanetData planet,
        PlanetATField? atf,
        bool runEval,
        ref double lastFill,
        ref int lastCount)
    {
        var factory = planet.factory;
        int activeCount = atf?.generatorCount ?? 0;
        var gens = ShieldInfo.GetGenerators(atf);
        double fill = ShieldInfo.GetGlobeFillRatio(atf);
        double defCov = ShieldInfo.GetGlobeDefenceCoverageRatio(atf);
        double? estAlpha = ShieldInfo.EstimateAlpha(atf);
        float k = ShieldInfo.GetK(atf);
        float simK = k > 0.01f ? k : 2.1f;
        float simR = planet.realRadius > 1f ? planet.realRadius : 200f;

        CountShieldEntitiesAndPrebuilds(factory, out int entityShields, out int prebuildShields);

        long energy = atf?.energy ?? 0L;
        long energyMax = atf?.energyMax ?? 0L;
        string stage = atf == null ? "无护盾系统"
            : energy < 1_440_000_000L ? "未启动(<1.44GJ) ⚠️不可测"
            : energy < 2_880_000_000L ? "低空护盾(1.44~2.88GJ) ⚠️α偏小"
            : energy >= energyMax - 1 ? "已充满 ✅可测"
            : "满支撑(≥2.88GJ) ✅可测";
        string stageShort = atf == null ? "无系统"
            : energy < 1_440_000_000L ? "未启动"
            : energy < 2_880_000_000L ? "低空"
            : energy >= energyMax - 1 ? "已充满"
            : "满支撑";

        double? deltaAlpha = null;
        int deltaAdded = 0;
        double deltaPerTower = 0.0;
        if (atf != null && lastFill >= 0 && fill > lastFill && activeCount > lastCount)
        {
            deltaAdded = activeCount - lastCount;
            deltaPerTower = (fill - lastFill) / deltaAdded;
            if (deltaPerTower > 0.0 && deltaPerTower < 0.5)
                deltaAlpha = Math.Acos(1.0 - 2.0 * deltaPerTower) * 180.0 / Math.PI;
        }
        if (atf != null)
        {
            lastFill = fill;
            lastCount = activeCount;
        }

        var towerDirs = new List<SVec3>(gens.Count);
        var towerStrengths = new List<float>(gens.Count);
        int weakTowerCount = 0;
        foreach (var g in gens)
        {
            var sv = new SVec3(g.x, g.y, g.z);
            float len = sv.Length();
            if (len > 1e-4f)
            {
                towerDirs.Add(new SVec3(sv.X / len, sv.Y / len, sv.Z / len));
                towerStrengths.Add(g.w);
                if (g.w < 0.99f) weakTowerCount++;
            }
        }

        var vt = atf?.physicsMeshVertsOriginal;
        bool hasGameMesh = vt != null && vt.Length > 0;
        var meshVerts = hasGameMesh ? ToUnitSVec3Array(vt!) : SphereMath.FibSphere(2617);
        SimReport? simReport = (runEval && towerDirs.Count > 0 && meshVerts.Length > 0)
            ? ATFieldSim.Evaluate(towerDirs, meshVerts, simR, simK)
            : null;

        return new DiagSnapshotContext
        {
            Planet = planet,
            Atf = atf,
            ActiveCount = activeCount,
            EntityShields = entityShields,
            PrebuildShields = prebuildShields,
            WeakTowerCount = weakTowerCount,
            Energy = energy,
            EnergyMax = energyMax,
            Stage = stage,
            StageShort = stageShort,
            Fill = fill,
            DefCov = defCov,
            EstAlpha = estAlpha,
            K = k,
            SimK = simK,
            SimR = simR,
            DeltaAlpha = deltaAlpha,
            DeltaAdded = deltaAdded,
            DeltaPerTower = deltaPerTower,
            TowerDirs = towerDirs,
            TowerStrengths = towerStrengths,
            HasGameMesh = hasGameMesh,
            RawMeshCount = hasGameMesh ? vt!.Length : 0,
            MeshVerts = meshVerts,
            SimReport = simReport,
        };
    }

    private static void ScanBlockedAndIndices(
        PlanetData planet,
        out SVec3[] buildingDirs,
        out SVec3[] veinDirs,
        out SphereBucketIndex? buildingIdx,
        out SphereBucketIndex? veinIdx)
    {
        var factory = planet.factory;
        if (factory != null)
        {
            var excl = new HashSet<int> { ShieldPlannerRunner.ShieldProtoId };
            buildingDirs = ToUnitSVec3Array(FactoryScanner.ScanBuildings(factory, 1, excl));
            veinDirs = ToUnitSVec3Array(FactoryScanner.ScanVeins(factory));
        }
        else
        {
            buildingDirs = Array.Empty<SVec3>();
            veinDirs = Array.Empty<SVec3>();
        }
        buildingIdx = buildingDirs.Length > 0 ? new SphereBucketIndex(buildingDirs, 16) : null;
        veinIdx = veinDirs.Length > 0 ? new SphereBucketIndex(veinDirs, 16) : null;
    }

    private static string BuildCompactMarkdown(
        DiagSnapshotContext ctx,
        LastSolveRecord? lastSolve,
        SVec3[] buildingDirs,
        SVec3[] veinDirs,
        SphereBucketIndex? buildingIdx,
        SphereBucketIndex? veinIdx)
    {
        var planet = ctx.Planet;
        var sb = new StringBuilder(2560);
        double autoAlpha = ShieldPlannerRunner.ComputeFullAlpha(planet);
        bool fullMode = PluginConfig.FullShield.Value;
        double effectiveAlpha = PluginConfig.AlphaAuto.Value
            ? (fullMode ? autoAlpha : 52.0)
            : PluginConfig.AlphaDeg.Value;

        sb.AppendLine("# DSP ShieldPlanner 诊断摘要");
        sb.AppendLine($"- 环境：`{DateTime.Now:yyyy-MM-dd HH:mm:ss}` | Mod `v{PluginInfo.PLUGIN_VERSION}` | 游戏 `{GameConfig.gameVersion}.{GameConfig.gameVersion.Build}`");
        sb.AppendLine($"- 星球：`{planet.displayName}` (id={planet.id}, `{planet.type}`, R=`{planet.realRadius:F1}m`, scale=`{planet.scale:F3}`, 含水=`{(planet.waterItemId != 0 ? "是" : "否")}`, 网格=`{(ctx.HasGameMesh ? ctx.RawMeshCount.ToString(CultureInfo.InvariantCulture) : "2617(回退)")}`)");
        sb.AppendLine($"- 配置：`{(fullMode ? "满盾" : "防降落")}` | α=`{(PluginConfig.AlphaAuto.Value ? $"自动({effectiveAlpha:F2}°)" : $"手动({effectiveAlpha:F2}°)")}` | 建筑缓冲=`{PluginConfig.BlockInflateDeg.Value:F1}°` | 矿脉=`{(PluginConfig.BlockVeins.Value ? $"{PluginConfig.VeinInflateDeg.Value:F1}°" : "关")}` | 装饰植被=`{(PluginConfig.BlockPlantedVege.Value ? "避让" : "关")}` | 网格=`{PluginConfig.GridDeg.Value:F2}°`");
        sb.AppendLine();

        sb.AppendLine("## 实测 vs Shader 仿真");
        sb.AppendLine($"- 塔数：实体 `{ctx.EntityShields}` | 预建 `{ctx.PrebuildShields}` | 生效 `{ctx.ActiveCount}`{(ctx.WeakTowerCount > 0 ? $"（弱场强 `{ctx.WeakTowerCount}`）" : "")} | 能量 `{ctx.Energy / 1e9:F2}/{ctx.EnergyMax / 1e9:F2}GJ` [{ctx.Stage}] | `_K={ctx.K:F4}`");
        if (ctx.DeltaAlpha.HasValue)
            sb.AppendLine($"- 差值反推（+{ctx.DeltaAdded} 塔，单塔 `{ctx.DeltaPerTower * 100:F3}%`）：等效 α ≈ `{ctx.DeltaAlpha.Value:F2}°`");
        else if (ctx.EstAlpha.HasValue && ctx.ActiveCount <= 2 && ctx.DefCov < 0.9)
            sb.AppendLine($"- 单塔参考（防降落反推）：α ≈ `{ctx.EstAlpha.Value:F1}°`");

        sb.AppendLine();
        sb.AppendLine("| 口径 | 游戏实测 | Shader 仿真 | 差值 |");
        sb.AppendLine("|---|---:|---:|---:|");
        if (ctx.SimReport != null)
        {
            double fDiff = (ctx.Fill - ctx.SimReport.FillRatio) * 100.0;
            double dDiff = (ctx.DefCov - ctx.SimReport.DefenceRatio) * 100.0;
            sb.AppendLine($"| 满盾完整度 | {ctx.Fill * 100:F4}% | {ctx.SimReport.FillRatio * 100:F4}% | {(fDiff >= 0 ? "+" : "")}{fDiff:F4}% |");
            sb.AppendLine($"| 防降落覆盖 | {ctx.DefCov * 100:F4}% | {ctx.SimReport.DefenceRatio * 100:F4}% | {(dDiff >= 0 ? "+" : "")}{dDiff:F4}% |");
        }
        else
        {
            sb.AppendLine($"| 满盾完整度 | {ctx.Fill * 100:F4}% | - | - |");
            sb.AppendLine($"| 防降落覆盖 | {ctx.DefCov * 100:F4}% | - | - |");
        }

        if (lastSolve != null && lastSolve.Planet == planet)
        {
            sb.AppendLine();
            sb.Append($"- 最近求解：`{lastSolve.ActionName}` (`{(lastSolve.FullShield ? "满盾" : "防降落")}`, α=`{lastSolve.Alpha:F2}°`, `{lastSolve.ElapsedSec:F2}s`) | 候选 `{lastSolve.CandidateCount}` | 已有 `{lastSolve.ExistingCount}` | 基础 `{lastSolve.PlanACount}`→`{lastSolve.FinalNewCount}` (`+{lastSolve.AddedCount}/-{lastSolve.PrunedCount}`) | 预测 `{lastSolve.PredictedFill * 100:F2}%`/`{lastSolve.PredictedDef * 100:F2}%`");
            if (lastSolve.HasPlacement)
                sb.Append($" | 放置 `{lastSolve.PlacedOk}`成/`{lastSolve.PlacedFail}`败/水`{lastSolve.WaterCount}`");
            sb.AppendLine();
        }

        sb.AppendLine();
        sb.AppendLine("## 禁点与缺口归因");
        sb.AppendLine($"- 建筑禁点 `{buildingDirs.Length}` ({FormatLatBands(buildingDirs)}){(veinDirs.Length > 0 ? $" | 矿脉 `{veinDirs.Length}` ({FormatLatBands(veinDirs)})" : "")}");

        if (ctx.SimReport != null)
        {
            var targetIndices = fullMode ? ctx.SimReport.DeficientFillIndices : ctx.SimReport.DeficientDefIndices;
            string modeLabel = fullMode ? "满盾" : "防降落";
            if (targetIndices.Count > 0)
            {
                var topGaps = ExtractTopGaps(targetIndices, ctx.MeshVerts, ctx.TowerDirs, ctx.SimR, ctx.SimK, fullMode, 5, 10.0);
                sb.AppendLine($"- {modeLabel}欠覆盖顶点 `{targetIndices.Count}/{ctx.MeshVerts.Length}`，Top-{topGaps.Count} 缺口：");
                sb.AppendLine();
                sb.AppendLine("| # | 坐标 | 满盾/防降落 | 距塔 | 距建/矿 | 归因 |");
                sb.AppendLine("|---:|---|---:|---:|---:|---|");
                for (int i = 0; i < topGaps.Count; i++)
                {
                    var g = topGaps[i];
                    double nearT = FindNearestAngleDeg(null, ctx.TowerDirs, g.Dir);
                    double nearB = FindNearestAngleDeg(buildingIdx, buildingDirs, g.Dir);
                    double nearV = FindNearestAngleDeg(veinIdx, veinDirs, g.Dir);
                    bool nearBlocked = nearB <= PluginConfig.BlockInflateDeg.Value + 1.0
                        || (PluginConfig.BlockVeins.Value && nearV <= PluginConfig.VeinInflateDeg.Value + 1.0);
                    string cause = nearBlocked ? "禁点受限" : "空地疑似洞";
                    sb.AppendLine($"| {i + 1} | ({g.Lat:F1}°,{g.Lon:F1}°) | {g.FillVal * 100:F1}%/{g.DefVal * 100:F1}% | {FmtDeg(nearT)} | {FmtDeg(nearB)}/{FmtDeg(nearV)} | {cause} |");
                }
            }
            else
            {
                sb.AppendLine(fullMode
                    ? "- 几何缺口：无（满盾 Shader 仿真 100.0000%）。"
                    : $"- 几何缺口：无（防降落 Shader 仿真 100.0000%；当前满盾完整度 {ctx.SimReport.FillRatio * 100:F2}%）。");
            }
        }

        if (ctx.TowerDirs.Count > 0 && ctx.SimReport != null)
        {
            var redReport = ATFieldSim.FindRedundantTowers(ctx.TowerDirs, ctx.MeshVerts, ctx.SimR, ctx.SimK);
            var redundantIds = new HashSet<int>();
            var redNums = new List<string>();
            for (int i = 0; i < ctx.TowerDirs.Count; i++)
            {
                bool isRed = fullMode
                    ? (redReport.FillDrops[i] <= 1e-6 && redReport.DefDrops[i] <= 1e-6)
                    : (redReport.DefDrops[i] <= 1e-6);
                if (isRed)
                {
                    redundantIds.Add(i);
                    redNums.Add((i + 1).ToString(CultureInfo.InvariantCulture));
                }
            }
            int redCount = redundantIds.Count;
            string redModeLabel = fullMode ? "满盾" : "防降落";
            var redLabel = redCount > 0 ? $"塔 {string.Join(",", redNums)}" : "无";

            sb.AppendLine();
            sb.AppendLine($"## 逐塔冗余与坐标（{ctx.TowerDirs.Count} 座 | {redModeLabel}口径冗余 {redCount}：{redLabel}）");
            sb.AppendLine("<details>");
            sb.AppendLine($"<summary>展开紧凑逐塔清单（{ctx.TowerDirs.Count} 座）</summary>");
            sb.AppendLine();
            sb.AppendLine("```text");
            sb.AppendLine("# id,lat,lon,w,nearTower,nearBlock,fillDrop%,defDrop%,redundant");
            var nearBlocks = new List<double>(ctx.TowerDirs.Count);
            for (int i = 0; i < ctx.TowerDirs.Count; i++)
            {
                var dir = ctx.TowerDirs[i];
                var (lat, lon) = ToLatLonGame(dir);
                double nearT = 360.0;
                for (int j = 0; j < ctx.TowerDirs.Count; j++)
                {
                    if (j == i) continue;
                    double a = SphereMath.AngleDeg(dir, ctx.TowerDirs[j]);
                    if (a < nearT) nearT = a;
                }
                double nearB = FindNearestAngleDeg(buildingIdx, buildingDirs, dir);
                double nearV = PluginConfig.BlockVeins.Value
                    ? FindNearestAngleDeg(veinIdx, veinDirs, dir)
                    : 360.0;
                double nearBlock = Math.Min(nearB, nearV);
                nearBlocks.Add(nearBlock);

                double fDrop = redReport.FillDrops[i] * 100.0;
                double dDrop = redReport.DefDrops[i] * 100.0;
                sb.AppendLine(FormattableString.Invariant(
                    $"{i + 1},{lat:F2},{lon:F2},{ctx.TowerStrengths[i]:F3},{FmtDeg(nearT)},{FmtDeg(nearBlock)},{fDrop:F3},{dDrop:F3},{(redundantIds.Contains(i) ? 1 : 0)}"));
            }
            nearBlocks.Sort();
            sb.AppendLine(FormattableString.Invariant(
                $"# nearBlock min={FmtDeg(nearBlocks[0])} med={FmtDeg(nearBlocks[nearBlocks.Count / 2])} buf={PluginConfig.BlockInflateDeg.Value:F1}"));
            sb.AppendLine("```");
            sb.AppendLine("</details>");
        }

        return sb.ToString();
    }

    private static string BuildSnapshotJson(
        DiagSnapshotContext ctx,
        LastSolveRecord? lastSolve,
        SVec3[] buildingDirs,
        SVec3[] veinDirs)
    {
        var p = ctx.Planet;
        bool fullMode = PluginConfig.FullShield.Value;
        double autoAlpha = ShieldPlannerRunner.ComputeFullAlpha(p);
        double effAlpha = PluginConfig.AlphaAuto.Value ? (fullMode ? autoAlpha : 52.0) : PluginConfig.AlphaDeg.Value;

        var sb = new StringBuilder(32768);
        sb.Append('{');
        sb.Append("\"schemaVersion\":1,");
        sb.Append($"\"timestamp\":\"{EscapeJson(DateTime.Now.ToString("o", CultureInfo.InvariantCulture))}\",");
        sb.Append($"\"modVersion\":\"{EscapeJson(PluginInfo.PLUGIN_VERSION)}\",");
        sb.Append($"\"gameVersion\":\"{EscapeJson($"{GameConfig.gameVersion}.{GameConfig.gameVersion.Build}")}\",");

        sb.Append("\"planet\":{");
        sb.Append($"\"id\":{p.id},");
        sb.Append($"\"name\":\"{EscapeJson(p.displayName)}\",");
        sb.Append($"\"type\":\"{EscapeJson(p.type.ToString())}\",");
        sb.Append(FormattableString.Invariant($"\"realRadius\":{p.realRadius:F2},"));
        sb.Append(FormattableString.Invariant($"\"scale\":{p.scale:F4},"));
        sb.Append($"\"waterItemId\":{p.waterItemId}");
        sb.Append("},");

        sb.Append("\"config\":{");
        sb.Append($"\"fullShield\":{(fullMode ? "true" : "false")},");
        sb.Append($"\"alphaAuto\":{(PluginConfig.AlphaAuto.Value ? "true" : "false")},");
        sb.Append(FormattableString.Invariant($"\"alphaDeg\":{PluginConfig.AlphaDeg.Value:F3},"));
        sb.Append(FormattableString.Invariant($"\"effectiveAlpha\":{effAlpha:F3},"));
        sb.Append(FormattableString.Invariant($"\"blockInflateDeg\":{PluginConfig.BlockInflateDeg.Value:F2},"));
        sb.Append($"\"blockVeins\":{(PluginConfig.BlockVeins.Value ? "true" : "false")},");
        sb.Append(FormattableString.Invariant($"\"veinInflateDeg\":{PluginConfig.VeinInflateDeg.Value:F2},"));
        sb.Append(FormattableString.Invariant($"\"gridDeg\":{PluginConfig.GridDeg.Value:F2}"));
        sb.Append("},");

        sb.Append("\"atField\":{");
        sb.Append($"\"generatorCount\":{ctx.ActiveCount},");
        sb.Append($"\"entityShields\":{ctx.EntityShields},");
        sb.Append($"\"prebuildShields\":{ctx.PrebuildShields},");
        sb.Append($"\"energy\":{ctx.Energy},");
        sb.Append($"\"energyMax\":{ctx.EnergyMax},");
        sb.Append(FormattableString.Invariant($"\"k\":{ctx.K:F4},"));
        sb.Append(FormattableString.Invariant($"\"globeFillRatio\":{ctx.Fill:F6},"));
        sb.Append(FormattableString.Invariant($"\"globeDefenceCoverageRatio\":{ctx.DefCov:F6}"));
        sb.Append("},");

        sb.Append("\"existingShields\":[");
        for (int i = 0; i < ctx.TowerDirs.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var d = ctx.TowerDirs[i];
            sb.Append(FormattableString.Invariant($"[{d.X:F4},{d.Y:F4},{d.Z:F4},{ctx.TowerStrengths[i]:F3}]"));
        }
        sb.Append("],");

        sb.Append("\"buildings\":");
        AppendVec3ArrayJson(sb, buildingDirs);
        sb.Append(',');

        sb.Append("\"veins\":");
        AppendVec3ArrayJson(sb, veinDirs);
        sb.Append(',');

        sb.Append("\"meshVerts\":");
        AppendVec3ArrayJson(sb, ctx.MeshVerts);
        sb.Append(',');

        sb.Append("\"lastSolve\":");
        if (lastSolve != null && lastSolve.Planet == p)
        {
            sb.Append('{');
            sb.Append($"\"action\":\"{EscapeJson(lastSolve.ActionName)}\",");
            sb.Append($"\"fullShield\":{(lastSolve.FullShield ? "true" : "false")},");
            sb.Append(FormattableString.Invariant($"\"alpha\":{lastSolve.Alpha:F3},"));
            sb.Append(FormattableString.Invariant($"\"elapsedSec\":{lastSolve.ElapsedSec:F3},"));
            sb.Append($"\"candidateCount\":{lastSolve.CandidateCount},");
            sb.Append($"\"existingCount\":{lastSolve.ExistingCount},");
            sb.Append($"\"planACount\":{lastSolve.PlanACount},");
            sb.Append($"\"addedCount\":{lastSolve.AddedCount},");
            sb.Append($"\"prunedCount\":{lastSolve.PrunedCount},");
            sb.Append($"\"finalNewCount\":{lastSolve.FinalNewCount},");
            sb.Append(FormattableString.Invariant($"\"predictedFill\":{lastSolve.PredictedFill:F6},"));
            sb.Append(FormattableString.Invariant($"\"predictedDef\":{lastSolve.PredictedDef:F6},"));
            sb.Append($"\"hasPlacement\":{(lastSolve.HasPlacement ? "true" : "false")},");
            sb.Append($"\"placedOk\":{lastSolve.PlacedOk},");
            sb.Append($"\"placedFail\":{lastSolve.PlacedFail},");
            sb.Append($"\"waterCount\":{lastSolve.WaterCount},");
            sb.Append("\"existingDirs\":");
            AppendVec3ArrayJson(sb, lastSolve.ExistingDirs);
            sb.Append(",\"newDirs\":");
            AppendVec3ArrayJson(sb, lastSolve.NewDirs);
            sb.Append('}');
        }
        else
        {
            sb.Append("null");
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static void AppendVec3ArrayJson(StringBuilder sb, IReadOnlyList<SVec3> vecs)
    {
        sb.Append('[');
        for (int i = 0; i < vecs.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var v = vecs[i];
            sb.Append(FormattableString.Invariant($"[{v.X:F4},{v.Y:F4},{v.Z:F4}]"));
        }
        sb.Append(']');
    }

    private static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    private static byte[] GzipCompress(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            gz.Write(raw, 0, raw.Length);
        return ms.ToArray();
    }

    private static string? SaveBundleToDisk(byte[] reportBytes, byte[] snapshotGzBytes, out int zipBytes)
    {
        zipBytes = 0;
        try
        {
            string dir = Path.Combine(Paths.ConfigPath, "DSP-ShieldPlanner");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"diag_bundle_{DateTime.Now:yyyyMMdd_HHmmss}.zip");

            var entries = new[]
            {
                ("report.md", reportBytes),
                ("snapshot.json.gz", snapshotGzBytes),
            };
            byte[] zipData = MiniZipWriter.Build(entries, DateTime.Now);
            File.WriteAllBytes(file, zipData);
            zipBytes = zipData.Length;

            var oldFiles = new DirectoryInfo(dir).GetFiles("diag_bundle_*.zip");
            if (oldFiles.Length > MaxRetainedBundles)
            {
                Array.Sort(oldFiles, (a, b) => b.CreationTimeUtc.CompareTo(a.CreationTimeUtc));
                for (int i = MaxRetainedBundles; i < oldFiles.Length; i++)
                {
                    try { oldFiles[i].Delete(); } catch { /* 忽略清理异常 */ }
                }
            }
            return file;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 导出完整排障包失败: {ex.Message}");
            return null;
        }
    }

    private static string FormatSize(int bytes)
        => bytes < 1024 ? $"{bytes} B" : $"{bytes / 1024.0:F1} KB";

    private static void CountShieldEntitiesAndPrebuilds(PlanetFactory? factory, out int entityCount, out int prebuildCount)
    {
        entityCount = 0;
        prebuildCount = 0;
        if (factory == null) return;

        var ePool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            if (ePool[i].protoId == ShieldPlannerRunner.ShieldProtoId)
                entityCount++;
        }

        var pPool = factory.prebuildPool;
        for (int i = 1; i < factory.prebuildCursor; i++)
        {
            if (pPool[i].protoId == ShieldPlannerRunner.ShieldProtoId)
                prebuildCount++;
        }
    }

    private static SVec3[] ToUnitSVec3Array(IReadOnlyList<Vector3> vecs)
    {
        var list = new List<SVec3>(vecs.Count);
        for (int i = 0; i < vecs.Count; i++)
        {
            var v = vecs[i];
            var s = new SVec3(v.x, v.y, v.z);
            float len = s.Length();
            if (len > 1e-4f)
                list.Add(new SVec3(s.X / len, s.Y / len, s.Z / len));
        }
        return list.ToArray();
    }

    private static List<GapInfo> ExtractTopGaps(
        List<int> deficientIndices,
        SVec3[] meshVerts,
        IReadOnlyList<SVec3> towerDirs,
        float simR,
        float simK,
        bool sortByFill,
        int maxCount,
        double minSepDeg)
    {
        float genR = simR + 0.2f;
        float invHalfR = 1.0f / (0.5f * simR);
        var gens = new SVec3[towerDirs.Count];
        for (int i = 0; i < towerDirs.Count; i++)
        {
            var d = SVec3.Normalize(towerDirs[i]);
            gens[i] = new SVec3(d.X * genR, d.Y * genR, d.Z * genR);
        }

        var all = new List<GapInfo>(deficientIndices.Count);
        foreach (int vi in deficientIndices)
        {
            var dir = meshVerts[vi];
            ATFieldSim.EvaluateVertex(dir, gens, simR, invHalfR, simK, out _, out _, out float fillF0, out float defF);
            var (lat, lon) = ToLatLonGame(dir);
            all.Add(new GapInfo(lat, lon, dir, fillF0, defF));
        }

        all.Sort((a, b) => sortByFill
            ? a.FillVal.CompareTo(b.FillVal)
            : a.DefVal.CompareTo(b.DefVal));

        var selected = new List<GapInfo>(maxCount);
        foreach (var item in all)
        {
            bool tooClose = false;
            foreach (var picked in selected)
            {
                if (SphereMath.AngleDeg(item.Dir, picked.Dir) < minSepDeg)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;
            selected.Add(item);
            if (selected.Count >= maxCount) break;
        }
        return selected;
    }

    private static double FindNearestAngleDeg(SphereBucketIndex? index, IReadOnlyList<SVec3> pts, SVec3 query)
    {
        if (pts.Count == 0) return 360.0;

        if (index != null)
        {
            foreach (double radius in new[] { 10.0, 30.0, 90.0 })
            {
                var hits = index.Query(query, radius);
                if (hits.Count == 0) continue;
                double best = 360.0;
                foreach (int idx in hits)
                {
                    double a = SphereMath.AngleDeg(query, pts[idx]);
                    if (a < best) best = a;
                }
                if (best < 300.0) return best;
            }
        }

        double fallbackBest = 360.0;
        for (int i = 0; i < pts.Count; i++)
        {
            double a = SphereMath.AngleDeg(query, pts[i]);
            if (a < fallbackBest) fallbackBest = a;
        }
        return fallbackBest;
    }

    private static string FormatLatBands(SVec3[] pts)
    {
        if (pts.Length == 0) return "无";
        var counts = new int[6];
        string[] labels = { "-90~-60°", "-60~-30°", "-30~0°", "0~30°", "30~60°", "60~90°" };
        for (int i = 0; i < pts.Length; i++)
        {
            double y = Math.Max(-1.0, Math.Min(1.0, pts[i].Y));
            double lat = Math.Asin(y) * 180.0 / Math.PI;
            int band = (int)Math.Floor((lat + 90.0) / 30.0);
            if (band < 0) band = 0;
            else if (band > 5) band = 5;
            counts[band]++;
        }

        var parts = new List<string>(6);
        for (int b = 0; b < 6; b++)
        {
            if (counts[b] > 0)
                parts.Add($"{labels[b]}:{counts[b]}");
        }
        return parts.Count > 0 ? string.Join(" | ", parts) : "无";
    }

    private static (double lat, double lon) ToLatLonGame(SVec3 dir)
    {
        double len = dir.Length();
        if (len < 1e-8) return (0.0, 0.0);
        double y = Math.Max(-1.0, Math.Min(1.0, dir.Y / len));
        double lat = Math.Asin(y) * 180.0 / Math.PI;
        double lon = Math.Atan2(dir.X, -dir.Z) * 180.0 / Math.PI;
        if (lon < 0.0) lon += 360.0;
        return (lat, lon);
    }

    private static string FmtDeg(double deg) => deg > 300.0 ? "∞" : $"{deg:F1}°";

    /// <summary>零依赖标准 PKZIP 写入器（STORE 模式 + UTF-8 文件名 + IEEE CRC-32）。</summary>
    private static class MiniZipWriter
    {
        private static readonly uint[] CrcTable = BuildCrcTable();

        private readonly struct EntryMeta
        {
            public readonly byte[] NameBytes;
            public readonly uint Crc;
            public readonly uint Size;
            public readonly uint LocalOffset;

            public EntryMeta(byte[] nameBytes, uint crc, uint size, uint localOffset)
            {
                NameBytes = nameBytes;
                Crc = crc;
                Size = size;
                LocalOffset = localOffset;
            }
        }

        public static byte[] Build(IReadOnlyList<(string name, byte[] data)> entries, DateTime timestamp)
        {
            PackDosTime(timestamp, out ushort dosTime, out ushort dosDate);
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            var metas = new List<EntryMeta>(entries.Count);

            foreach (var (name, data) in entries)
            {
                byte[] nameBytes = Encoding.UTF8.GetBytes(name);
                uint crc = ComputeCrc32(data);
                uint size = (uint)data.Length;
                uint localOffset = (uint)ms.Position;

                bw.Write(0x04034B50u);
                bw.Write((ushort)20);
                bw.Write((ushort)0x0800);
                bw.Write((ushort)0);
                bw.Write(dosTime);
                bw.Write(dosDate);
                bw.Write(crc);
                bw.Write(size);
                bw.Write(size);
                bw.Write((ushort)nameBytes.Length);
                bw.Write((ushort)0);
                bw.Write(nameBytes);
                bw.Write(data);

                metas.Add(new EntryMeta(nameBytes, crc, size, localOffset));
            }

            uint cdOffset = (uint)ms.Position;
            foreach (var m in metas)
            {
                bw.Write(0x02014B50u);
                bw.Write((ushort)20);
                bw.Write((ushort)20);
                bw.Write((ushort)0x0800);
                bw.Write((ushort)0);
                bw.Write(dosTime);
                bw.Write(dosDate);
                bw.Write(m.Crc);
                bw.Write(m.Size);
                bw.Write(m.Size);
                bw.Write((ushort)m.NameBytes.Length);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write(0u);
                bw.Write(m.LocalOffset);
                bw.Write(m.NameBytes);
            }
            uint cdSize = (uint)ms.Position - cdOffset;

            bw.Write(0x06054B50u);
            bw.Write((ushort)0);
            bw.Write((ushort)0);
            bw.Write((ushort)metas.Count);
            bw.Write((ushort)metas.Count);
            bw.Write(cdSize);
            bw.Write(cdOffset);
            bw.Write((ushort)0);
            bw.Flush();
            return ms.ToArray();
        }

        private static void PackDosTime(DateTime dt, out ushort time, out ushort date)
        {
            int year = Math.Max(1980, Math.Min(2107, dt.Year));
            time = (ushort)((dt.Hour << 11) | (dt.Minute << 5) | (dt.Second >> 1));
            date = (ushort)(((year - 1980) << 9) | (dt.Month << 5) | dt.Day);
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
            return table;
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
                crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
