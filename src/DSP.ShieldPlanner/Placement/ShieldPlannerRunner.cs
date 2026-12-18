using System.Collections.Generic;
using System.Threading;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Solver;
using UnityEngine;
using NumVec3 = DSP.ShieldPlanner.Solver.SVec3;

namespace DSP.ShieldPlanner.Placement;

/// <summary>求解选项。</summary>
public sealed class PlannerOptions
{
    /// <summary>目标模式：true=满盾 100%（α 默认 38.05°，物理场高度 60.8m 几何推导），false=防降落（α 默认 52°）。</summary>
    public bool FullShield = true;
    /// <summary>覆盖角半径(度)；null=用模式默认。</summary>
    public double? AlphaDeg = null;
    /// <summary>是否把矿脉当禁点（默认 true：护盾不压矿脉）。</summary>
    public bool BlockVeins = true;
    /// <summary>矿脉禁点膨胀(度)。</summary>
    public double VeinInflateDeg = 1.5;
    /// <summary>候选网格间隔(度)。</summary>
    public double GridDeg = 1.0;
    /// <summary>禁点膨胀(度)。</summary>
    public double BlockInflateDeg = 1.5;
    /// <summary>黑雾避让模式。</summary>
    public DarkFogAvoidMode DarkFogMode = DarkFogAvoidMode.Buildings;
    /// <summary>引怪模式额外安全余量（米）。</summary>
    public double DarkFogAggroMarginM = 8.0;
    /// <summary>是否避让手动种植的装饰植被（0.10.35 植被移植/造景）。</summary>
    public bool BlockPlantedVege = true;
}

/// <summary>求解输出结果（用于主线程落地与面板/横幅展示）。</summary>
public sealed class PlanOutcome
{
    public List<SVec3> Dirs = new();
    public bool FullShield;
    public int ExistingCount;
    public int CandidateCount;
    public int PlanACount;
    public int AddedCount;
    public int PrunedCount;
    public double VerifyCoverage;
    public double ExactFillRatio;
    public double ExactDefenceRatio;
    public double Alpha;
    public int HoleCount;
}

/// <summary>
/// 主线程快照：把游戏数据（禁点/已有护盾）转成纯数据，供后台线程计算。
/// Unity 对象只能在主线程访问，因此快照在主线程完成。
/// </summary>
public sealed class PlanSnapshot
{
    public SVec3[] Blocked = System.Array.Empty<SVec3>();   // 禁点（单位向量）：建筑 + 已有盾
    public SVec3[] VeinBlocked = System.Array.Empty<SVec3>();  // 禁点（单位向量）：矿脉（独立膨胀）
    public BlockedZone[] BlockedZones = System.Array.Empty<BlockedZone>(); // 统一变半径禁区：玩家建筑/预建造/已有盾 + 装饰植被 + 黑雾建筑碰撞体 + 黑雾特种圈
    public bool HasDarkFogZones;                                     // 是否存在黑雾特种禁区（用于提示文案）
    public bool BlockPlantedVege = true;
    public SVec3[] PlantedVegeNoColliderPositions = System.Array.Empty<SVec3>(); // 无碰撞体装饰植被世界坐标（代拍兜底）
    public SVec3[] InitialShields = System.Array.Empty<SVec3>();  // 已有护盾（单位向量，作为初始覆盖源）
    public SVec3[] MeshVerts = System.Array.Empty<SVec3>();      // 游戏物理网格判定点（Solver Z-up 单位向量）
    public float PlanetRadius = 200f;
    public float FieldK = 2.1f;
    public double Alpha;
    public bool FullShield;
    public double GridDeg;
    public double BlockInflateDeg;
    public double VeinInflateDeg;
    public DarkFogAvoidMode DarkFogMode = DarkFogAvoidMode.Buildings;
    public float DarkFogAggroMarginM = 8f;
    // 诊断信息
    public double GlobeFillRatio;
    public double? EstimatedAlpha;

    // 求解期间建造变化检测（落地前对比）
    public int EntityCursor;
    public int PrebuildCursor;
}

/// <summary>代拍落地汇总（含自动铺地基统计）。</summary>
public struct PlacementReport
{
    public int Ok;
    public int Fail;
    /// <summary>最终仍未铺上地基的水面/低地护盾座数（需玩家手动补）。</summary>
    public int WaterCount;
    /// <summary>是否通过游戏原生流程铺过地基。</summary>
    public bool FoundationPaved;
    public int FoundationsUsed;
    public long NetSandDelta;
}

/// <summary>
/// 主流程：主线程快照 → 后台线程求解 → 主线程落地（吸附/放置）。
/// </summary>
public static class ShieldPlannerRunner
{
    public const int ShieldProtoId = 3008;   // 行星护盾发生器

    /// <summary>
    /// 游戏坐标系（Y 轴极轴，lat=asin(y), lon=atan2(x,-z)）→ 求解器坐标系（Z 轴极轴，lat=asin(Z), lon=atan2(Y,X)）。
    /// 正交等距变换：保持单位长度、点积与角距完全不变，避免高纬种子与真实厂区/矿脉错轴。
    /// </summary>
    internal static SVec3 GameToSolver(Vector3 g) => new(-g.z, g.x, g.y);

    /// <summary>求解器坐标系（Z 轴极轴）→ 游戏坐标系（Y 轴极轴）。</summary>
    internal static Vector3 SolverToGame(SVec3 s) => new(s.Y, s.Z, -s.X);

    /// <summary>纯 SVec3 版：游戏 Y-up → 求解器 Z-up（供后台线程使用）。</summary>
    internal static SVec3 GameToSolverSv(SVec3 g) => new(-g.Z, g.X, g.Y);

    /// <summary>纯 SVec3 版：求解器 Z-up → 游戏 Y-up（供后台线程使用）。</summary>
    internal static SVec3 SolverToGameSv(SVec3 s) => new(s.Y, s.Z, -s.X);

    /// <summary>主线程：快照星球数据 + 输出护盾诊断（真实覆盖%）。</summary>
    public static PlanSnapshot? Snapshot(PlannerOptions opt)
    {
        var planet = GameMain.localPlanet;
        var factory = planet?.factory;
        if (factory == null || planet == null)
        {
            Plugin.Log.LogWarning("[ShieldPlanner] 未在星球上（无工厂），无法规划。");
            return null;
        }

        // ⚠️ 防御性 clamp：建筑额外留白下限 0.0°（真实碰撞体已精确避让，0° 即贴边不重叠）。
        double blockInflate = System.Math.Max(0.0, System.Math.Min(10.0, opt.BlockInflateDeg));
        double veinInflate = System.Math.Max(0.5, System.Math.Min(10.0, opt.VeinInflateDeg));
        double gridDeg = System.Math.Max(0.5, System.Math.Min(2.0, opt.GridDeg));
        double darkFogMargin = System.Math.Max(0.0, System.Math.Min(40.0, opt.DarkFogAggroMarginM));

        // 禁区：玩家建筑/预建造/已有盾 + 可选矿脉 + 黑雾建筑碰撞体 + 黑雾特种圈 + 可选装饰植被。
        var buildingScan = FactoryScanner.ScanBuildingColliders(factory, ShieldProtoId);
        var veins = opt.BlockVeins ? FactoryScanner.ScanVeins(factory) : new List<Vector3>();
        var existing = FactoryScanner.ScanExistingShields(factory, ShieldProtoId);
        var dfScan = FactoryScanner.ScanDarkFog(factory, opt.DarkFogMode, (float)darkFogMargin);
        var vegeScan = opt.BlockPlantedVege ? FactoryScanner.ScanPlantedVeges(factory) : new VegeScanResult();

        Plugin.Log.LogInfo($"[ShieldPlanner] 禁区：建筑 {buildingScan.BuildingCount}（无碰撞体回退 {buildingScan.ColliderFallbackCount}）" +
                           $" + 已有盾 {buildingScan.ShieldCount} + 装饰植被 {vegeScan.Count}（{(opt.BlockPlantedVege ? "避让" : "不避让")}）" +
                           $" + 黑雾建筑 {dfScan.Buildings} + 矿脉 {veins.Count}（膨胀 {veinInflate:F1}°）" +
                           $" | 碰撞体禁区 {buildingScan.Zones.Count + vegeScan.Zones.Count + dfScan.BuildingColliderZones.Count} 个（额外留白 {blockInflate:F1}°）");
        if (opt.DarkFogMode != DarkFogAvoidMode.Ignore)
            Plugin.Log.LogInfo($"[ShieldPlanner] 黑雾避让（{opt.DarkFogMode}，余量 {darkFogMargin:F0}m）：" +
                               $"活跃基地 {dfScan.ActiveBases}，地热坑 {dfScan.Craters}，警戒/射程圈 {dfScan.AggroZones}，最大半径 {dfScan.MaxRadiusM:F1}m");

        var atf = ShieldInfo.GetATField();
        double fill = ShieldInfo.GetGlobeFillRatio(atf);
        double cov = ShieldInfo.GetGlobeDefenceCoverageRatio(atf);
        double? estAlpha = ShieldInfo.EstimateAlpha(atf);
        float fk = ShieldInfo.GetK(atf);
        Plugin.Log.LogInfo($"[ShieldPlanner] 诊断：球壳完整度(满盾) {fill * 100:F2}%，防降落覆盖 {cov * 100:F2}%" +
                           $"（场参数 _K={(fk > 0.01f ? fk : 2.1f):F2}）");

        double alpha = opt.AlphaDeg ?? (opt.FullShield ? ComputeFullAlpha(planet) : 52.0);
        Plugin.Log.LogInfo($"[ShieldPlanner] 星球 realRadius={planet.realRadius:F1}m（sf={planet.scale:F3}），" +
                           $"求解 α={alpha:F2}°");
        var snap = new PlanSnapshot
        {
            Alpha = alpha,
            FullShield = opt.FullShield,
            GridDeg = gridDeg,
            BlockInflateDeg = blockInflate,
            VeinInflateDeg = veinInflate,
            DarkFogMode = opt.DarkFogMode,
            DarkFogAggroMarginM = (float)darkFogMargin,
            BlockPlantedVege = opt.BlockPlantedVege,
            PlanetRadius = planet.realRadius > 1f ? planet.realRadius : 200f,
            FieldK = fk > 0.01f ? fk : 2.1f,
            GlobeFillRatio = fill,
            EstimatedAlpha = estAlpha,
            EntityCursor = factory.entityCursor,
            PrebuildCursor = factory.prebuildCursor,
            HasDarkFogZones = dfScan.Zones.Count > 0,
        };
        // Blocked 保持空：建筑/已有盾/黑雾建筑/装饰植被全部走精确碰撞体变半径禁区。
        snap.Blocked = System.Array.Empty<SVec3>();
        var veinArr = new SVec3[veins.Count];
        for (int i = 0; i < veins.Count; i++)
            veinArr[i] = GameToSolver(veins[i]);
        snap.VeinBlocked = veinArr;

        // 汇总变半径禁区：碰撞体禁区叠加建筑额外留白，黑雾特种圈保持精确米制半径。
        int zoneCount = buildingScan.Zones.Count + vegeScan.Zones.Count +
                        dfScan.BuildingColliderZones.Count + dfScan.Zones.Count;
        if (zoneCount > 0)
        {
            var zones = new BlockedZone[zoneCount];
            int zi = 0;
            void AddMeterZones(List<(Vector3 Dir, float RadiusM)> src, double extraDeg)
            {
                for (int i = 0; i < src.Count; i++)
                {
                    var z = src[i];
                    double deg = FactoryScanner.MetersToAngleDeg(z.RadiusM, snap.PlanetRadius) + extraDeg;
                    zones[zi++] = new BlockedZone(GameToSolver(z.Dir), System.Math.Max(0.0, deg));
                }
            }
            AddMeterZones(buildingScan.Zones, blockInflate);
            AddMeterZones(vegeScan.Zones, blockInflate);
            AddMeterZones(dfScan.BuildingColliderZones, blockInflate);
            AddMeterZones(dfScan.Zones, 0.0);
            snap.BlockedZones = zones;
        }

        if (vegeScan.NoColliderPositions.Count > 0)
        {
            var vp = new SVec3[vegeScan.NoColliderPositions.Count];
            for (int i = 0; i < vp.Length; i++)
            {
                var p = vegeScan.NoColliderPositions[i];
                vp[i] = new SVec3(p.x, p.y, p.z);   // 世界坐标（非方向），供代拍距离兜底
            }
            snap.PlantedVegeNoColliderPositions = vp;
        }

        var ex = new SVec3[existing.Count];
        for (int i = 0; i < existing.Count; i++)
            ex[i] = GameToSolver(existing[i]);
        snap.InitialShields = ex;
        // 游戏物理网格判定点（护盾覆盖的官方判定顶点，模长 0.5 → 归一化并转换到求解器坐标）
        if (atf?.physicsMeshVertsOriginal != null)
        {
            var mv = atf.physicsMeshVertsOriginal;
            var mesh = new SVec3[mv.Length];
            for (int i = 0; i < mv.Length; i++)
            {
                var v = mv[i].normalized;
                mesh[i] = GameToSolver(v);
            }
            snap.MeshVerts = mesh;
        }
        return snap;
    }

    /// <summary>
    /// 满盾覆盖角半径（度）：α = 2·asin((R + 60.8) / (4R))。
    /// 依据：shader 归一化距离 dist/(0.5·R_mesh·w) 覆盖边界 + kFieldAltitude=60.8 物理场高度
    /// （PlanetATField 反编译 0.10.34+）；社区实测（20盾100%、8盾51.39%）校准一致。
    /// ⚠️ 2026-08-09 校准回退：0.9054 因子（34.45°）取消——网上社区实测（DSP Wiki/Steam）：
    /// 20 盾正十二面体布局在 400m 星球可达 99.98%（加 1-2 盾 100%），星球仅 400m/1600m 两种。
    /// 用户 21 盾仅 99.237% 说明问题在布局质量（Fibonacci 网格种子≠精确十二面体 + 吸附偏差），
    /// 不在 α。α=38.05（R=200）保持几何公式，布局改进见种子生成（精确十二面体候选）。
    /// </summary>
    public static double ComputeFullAlpha(PlanetData? planet = null)
    {
        double r = planet?.realRadius ?? 200.0;
        double rm = r + 60.8;
        double v = rm / (4.0 * r);
        if (v > 1.0) v = 1.0;
        return 2.0 * System.Math.Asin(v) * 180.0 / System.Math.PI;
    }

    /// <summary>
    /// 放置护盾，放置前检测避让（避免压在已有建筑/预建造队列上），失败时就近螺旋搜索（角距递增 0.5°~2°）找可建格点。
    /// 返回 prebuild id，全部失败返回负值。
    /// </summary>
    private static int PlaceWithFallback(PlanetFactory factory, PlanetData planet, UnityEngine.Vector3 snap,
        DarkFogAvoidMode darkFogMode, float darkFogAggroMarginM,
        bool avoidPlantedVege, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions)
    {
        if (PrebuildPlacer.IsClearForShield(factory, snap, 2.6f, darkFogMode, darkFogAggroMarginM,
                avoidPlantedVege, plantedVegeNoColliderPositions))
        {
            int pid = PrebuildPlacer.PlaceShield(factory, snap);
            if (pid > 0) return pid;
        }
        var dir = snap.normalized;
        var sdir = new SVec3(dir.x, dir.y, dir.z);
        for (int ring = 1; ring <= 4; ring++)
        {
            double stepDeg = 0.5 * ring;
            for (int k = 1; k <= 12; k++)
            {
                double lonOff = 360.0 * k / 12.0;
                double latOff = stepDeg;
                var cand = SphereMath.LatLonDir(latOff, lonOff, sdir);   // 沿环试探
                var gridPos = GridSnapper.SnapFromDir(planet, new UnityEngine.Vector3(cand.X, cand.Y, cand.Z));
                if (!PrebuildPlacer.IsClearForShield(factory, gridPos, 2.6f, darkFogMode, darkFogAggroMarginM,
                        avoidPlantedVege, plantedVegeNoColliderPositions)) continue;
                int pid = PrebuildPlacer.PlaceShield(factory, gridPos);
                if (pid > 0) return pid;
            }
        }
        return -1;
    }
    /// <summary>后台线程：纯算法求解 + 精确 ComputeShader 仿真补洞与剪枝（不触碰任何 Unity API）。</summary>
    public static PlanOutcome Compute(PlanSnapshot snap, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var samples = SphereMath.FibSphere(20000);
        if (snap.MeshVerts.Length > 0)
        {
            var all = new SVec3[samples.Length + snap.MeshVerts.Length];
            System.Array.Copy(samples, all, samples.Length);
            System.Array.Copy(snap.MeshVerts, 0, all, samples.Length, snap.MeshVerts.Length);
            samples = all;
        }
        ct.ThrowIfCancellationRequested();
        var candidates = SphereCoverSolver.BuildCandidates(snap.GridDeg, snap.Blocked, snap.BlockInflateDeg,
            snap.VeinBlocked, snap.VeinInflateDeg, snap.BlockedZones, ct);
        Plugin.Log.LogInfo($"[ShieldPlanner] α={snap.Alpha:F1}° 候选 {candidates.Length} 个（判定采样 {samples.Length} 点，含游戏网格顶点 {snap.MeshVerts.Length}），后台求解中…");

        if (candidates.Length == 0)
        {
            string dfTip = snap.HasDarkFogZones ? "/黑雾避让" : "";
            Plugin.Log.LogWarning($"[ShieldPlanner] 无可用候选放置点（请调小建筑/矿脉{dfTip}缓冲后重试）");
            return new PlanOutcome
            {
                FullShield = snap.FullShield,
                ExistingCount = snap.InitialShields.Length,
                CandidateCount = 0,
                Alpha = snap.Alpha,
            };
        }

        // 方案 A：基础几何求解（Z-up）
        ct.ThrowIfCancellationRequested();
        var resultA = SphereCoverSolver.Solve(candidates, samples, snap.Alpha,
            snap.FullShield ? "20" : "7", 8.0, snap.InitialShields, ct);

        // 转换到 Game Y-up 坐标，执行精确 ComputeShader（fieldGenerateShader）补洞与冗余剪枝
        ct.ThrowIfCancellationRequested();
        var meshGame = snap.MeshVerts.Length > 0
            ? new SVec3[snap.MeshVerts.Length]
            : SphereMath.FibSphere(2617);
        if (snap.MeshVerts.Length > 0)
        {
            for (int i = 0; i < snap.MeshVerts.Length; i++)
                meshGame[i] = SolverToGameSv(snap.MeshVerts[i]);
        }
        var initGame = new SVec3[snap.InitialShields.Length];
        for (int i = 0; i < snap.InitialShields.Length; i++)
            initGame[i] = SolverToGameSv(snap.InitialShields[i]);
        var candGame = new SVec3[candidates.Length];
        for (int i = 0; i < candidates.Length; i++)
            candGame[i] = SolverToGameSv(candidates[i]);
        var chosenGameA = new List<SVec3>(resultA.ChosenDirs.Count);
        foreach (var d in resultA.ChosenDirs)
            chosenGameA.Add(SolverToGameSv(d));

        var simA = ATFieldSim.Evaluate(
            ConcatGameDirs(initGame, chosenGameA), meshGame, snap.PlanetRadius, snap.FieldK, ct);

        var refine = ATFieldSim.RefineAndPrune(
            chosenGameA, initGame, candGame, meshGame,
            snap.FullShield, snap.PlanetRadius, snap.FieldK, 12, ct);

        var finalDirs = new List<SVec3>(refine.Dirs.Count);
        foreach (var g in refine.Dirs)
            finalDirs.Add(GameToSolverSv(g));

        var comboB = new List<SVec3>(finalDirs);
        comboB.AddRange(snap.InitialShields);
        double verifyB = SphereCoverSolver.Verify(comboB.ToArray(), snap.Alpha, 41000, ct);
        var rep = refine.FinalReport;

        Plugin.Log.LogInfo($"[ShieldPlanner] 方案对比：基础 {resultA.ChosenDirs.Count} 盾" +
                           $"（Shader 满盾 {simA.FillRatio * 100:F2}% / 防降落 {simA.DefenceRatio * 100:F2}%）→ " +
                           $"Shader 精修（+{refine.AddedCount} 补洞 / -{refine.PrunedCount} 剪枝）" +
                           $"{finalDirs.Count} 盾（满盾 {rep.FillRatio * 100:F2}% / 防降落 {rep.DefenceRatio * 100:F2}%，数学复验 {verifyB * 100:F4}%）");

        if (snap.FullShield && rep.FillRatio < 0.9999 && rep.WorstFillIdx >= 0)
        {
            var w = meshGame[rep.WorstFillIdx];
            double wLat = System.Math.Asin(System.Math.Max(-1.0, System.Math.Min(1.0, w.Y))) * 180.0 / System.Math.PI;
            double wLon = System.Math.Atan2(w.X, -w.Z) * 180.0 / System.Math.PI;
            if (wLon < 0) wLon += 360.0;
            Plugin.Log.LogWarning($"[ShieldPlanner] 注意：精确 Shader 满盾完整度为 {rep.FillRatio * 100:F2}%（最大缺口在 ({wLat:F1}°, {wLon:F1}°) 填充 {rep.WorstFillVal * 100:F1}%）——" +
                                  "通常因缺口附近被建筑/矿脉占满导致无法再补");
        }
        else if (!snap.FullShield && rep.DefenceRatio < 0.9999 && rep.WorstDefIdx >= 0)
        {
            var w = meshGame[rep.WorstDefIdx];
            double wLat = System.Math.Asin(System.Math.Max(-1.0, System.Math.Min(1.0, w.Y))) * 180.0 / System.Math.PI;
            double wLon = System.Math.Atan2(w.X, -w.Z) * 180.0 / System.Math.PI;
            if (wLon < 0) wLon += 360.0;
            Plugin.Log.LogWarning($"[ShieldPlanner] 注意：精确 Shader 防降落覆盖为 {rep.DefenceRatio * 100:F2}%（最大缺口在 ({wLat:F1}°, {wLon:F1}°)）");
        }

        int totalShields = snap.InitialShields.Length + finalDirs.Count;
        if (totalShields > 80)
            Plugin.Log.LogWarning($"[ShieldPlanner] 注意：已有 {snap.InitialShields.Length} + 新增 {finalDirs.Count} = {totalShields} 个护盾，" +
                                  "超过游戏单球上限 80（generatorMatrix[80]）——超出部分无法生效，建议增大 α 或清理多余护盾后重算");

        return new PlanOutcome
        {
            Dirs = finalDirs,
            FullShield = snap.FullShield,
            ExistingCount = snap.InitialShields.Length,
            CandidateCount = candidates.Length,
            PlanACount = resultA.ChosenDirs.Count,
            AddedCount = refine.AddedCount,
            PrunedCount = refine.PrunedCount,
            VerifyCoverage = verifyB,
            ExactFillRatio = rep.FillRatio,
            ExactDefenceRatio = rep.DefenceRatio,
            Alpha = snap.Alpha,
            HoleCount = resultA.DebugHoles.Length,
        };
    }

    private static SVec3[] ConcatGameDirs(SVec3[] initialGame, List<SVec3> chosenGame)
    {
        var all = new SVec3[initialGame.Length + chosenGame.Count];
        for (int i = 0; i < initialGame.Length; i++) all[i] = initialGame[i];
        for (int i = 0; i < chosenGame.Count; i++) all[initialGame.Length + i] = chosenGame[i];
        return all;
    }

    /// <summary>
    /// 第一阶段：把求解方向解析为最终可放置格点（就近螺旋避让 + 同批互不重叠）。
    /// 返回的落点列表与 dirs 一一对应（失败的方向不进入结果，计入 failCount）。
    /// </summary>
    public static List<Vector3> ResolvePlacementPositions(PlanetFactory factory, PlanetData planet,
        List<SVec3> dirs, DarkFogAvoidMode darkFogMode, float darkFogAggroMarginM,
        bool avoidPlantedVege, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions,
        out int failCount)
    {
        var resolved = new List<Vector3>(dirs.Count);
        failCount = 0;
        for (int i = 0; i < dirs.Count; i++)
        {
            var gameDir = SolverToGame(dirs[i]);
            var snap = GridSnapper.SnapFromDir(planet, gameDir);
            var (lat, lon) = GridSnapper.ToLatLon(snap);
            if (TryResolvePosition(factory, planet, snap, resolved, darkFogMode, darkFogAggroMarginM,
                    avoidPlantedVege, plantedVegeNoColliderPositions, out var chosen))
            {
                resolved.Add(chosen);
            }
            else
            {
                failCount++;
                Plugin.Log.LogWarning($"  [{i + 1}] 放置失败（含就近搜索）({lat:F2}°, {lon:F2}°)");
            }
        }
        return resolved;
    }

    private const float PlacementMinGapM = 2.6f;

    /// <summary>检查某落点是否满足与同批已选点的最小间距以及工厂/黑雾/植被避让规则。</summary>
    private static bool IsPositionClearForBatch(PlanetFactory factory, Vector3 p, List<Vector3> taken,
        DarkFogAvoidMode darkFogMode, float darkFogAggroMarginM,
        bool avoidPlantedVege, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions)
    {
        float gapSq = PlacementMinGapM * PlacementMinGapM;
        for (int t = 0; t < taken.Count; t++)
            if ((taken[t] - p).sqrMagnitude < gapSq) return false;
        return PrebuildPlacer.IsClearForShield(factory, p, PlacementMinGapM, darkFogMode, darkFogAggroMarginM,
            avoidPlantedVege, plantedVegeNoColliderPositions);
    }

    /// <summary>单点解析：原点不可用则按角距递增的 12 方位环搜索，并避开同批已选落点。</summary>
    private static bool TryResolvePosition(PlanetFactory factory, PlanetData planet, Vector3 snap,
        List<Vector3> taken, DarkFogAvoidMode darkFogMode, float darkFogAggroMarginM,
        bool avoidPlantedVege, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions,
        out Vector3 chosen)
    {
        chosen = snap;
        if (IsPositionClearForBatch(factory, snap, taken, darkFogMode, darkFogAggroMarginM,
                avoidPlantedVege, plantedVegeNoColliderPositions))
            return true;

        var dir = snap.normalized;
        var sdir = new SVec3(dir.x, dir.y, dir.z);
        for (int ring = 1; ring <= 4; ring++)
        {
            double stepDeg = 0.5 * ring;
            for (int k = 1; k <= 12; k++)
            {
                double lonOff = 360.0 * k / 12.0;
                var cand = SphereMath.LatLonDir(stepDeg, lonOff, sdir);
                var gridPos = GridSnapper.SnapFromDir(planet, new Vector3(cand.X, cand.Y, cand.Z));
                if (!IsPositionClearForBatch(factory, gridPos, taken, darkFogMode, darkFogAggroMarginM,
                        avoidPlantedVege, plantedVegeNoColliderPositions)) continue;
                chosen = gridPos;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 格点吸附与碰撞避让后，用真实最终落点在 4 组真实全局建造序（正序、倒序、两组固定种子洗牌）上
    /// 重新跑精确 Shader 仿真（避免逐顶点最坏序在干净 20 盾上产生不可能的假欠覆盖导致暴增塔数）。
    /// 若最差全局序仍低于阈值（满盾 >= 99.995% 即游戏显示 100.00%，防降落 100%），
    /// 则绕最大缺口按实际可落格点就近补洞（候选置于 index 0 评估以避免末尾 smax 偏置）。
    /// </summary>
    public static int VerifyAndPatchResolvedPositions(PlanetFactory factory, PlanetData planet,
        PlanSnapshot snap, PlanOutcome outcome, List<Vector3> resolved,
        DarkFogAvoidMode darkFogMode, float darkFogAggroMarginM,
        bool avoidPlantedVege, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions,
        int maxPostPatch = 6)
    {
        var meshGame = snap.MeshVerts.Length > 0
            ? new SVec3[snap.MeshVerts.Length]
            : SphereMath.FibSphere(2617);
        if (snap.MeshVerts.Length > 0)
        {
            for (int i = 0; i < snap.MeshVerts.Length; i++)
                meshGame[i] = SolverToGameSv(snap.MeshVerts[i]);
        }
        var initGame = new SVec3[snap.InitialShields.Length];
        for (int i = 0; i < snap.InitialShields.Length; i++)
            initGame[i] = SolverToGameSv(snap.InitialShields[i]);

        SVec3[] BuildAllGameDirs()
        {
            var all = new SVec3[initGame.Length + resolved.Count];
            for (int i = 0; i < initGame.Length; i++) all[i] = initGame[i];
            for (int i = 0; i < resolved.Count; i++)
            {
                var n = resolved[i].normalized;
                all[initGame.Length + i] = new SVec3(n.x, n.y, n.z);
            }
            return all;
        }

        SimReport EvaluateMultiOrder(SVec3[] dirs, SVec3[] verts)
            => ATFieldSim.EvaluateMultiOrder(dirs, verts, snap.FullShield, snap.PlanetRadius, snap.FieldK);

        bool IsTargetReached(SimReport r)
            => snap.FullShield ? (r.FillRatio >= ATFieldSim.MultiOrderFullTargetRatio) : (r.DefSum >= r.MaxSum);

        var rep = EvaluateMultiOrder(BuildAllGameDirs(), meshGame);
        outcome.ExactFillRatio = rep.FillRatio;
        outcome.ExactDefenceRatio = rep.DefenceRatio;

        if (IsTargetReached(rep)) return 0;

        string modeName = snap.FullShield ? "满盾" : "防降落";
        double ratio = snap.FullShield ? rep.FillRatio : rep.DefenceRatio;
        int initDefCount = snap.FullShield ? rep.DeficientFillIndices.Count : rep.DeficientDefIndices.Count;
        Plugin.Log.LogInfo($"[ShieldPlanner] 格点吸附/多建造序复核后{modeName}完整度 {ratio * 100:F2}%" +
                           $"（欠覆盖 {initDefCount}/{meshGame.Length} 顶点），按实际可落格点补洞…");

        double[] searchRingsDeg = { 0.0, 2.5, 5.0, 8.5, 12.5, 17.5, 23.0, 29.0 };
        const int MaxPatchCands = 32;
        int patched = 0;

        for (int step = 0; step < maxPostPatch; step++)
        {
            var deficient = snap.FullShield ? rep.DeficientFillIndices : rep.DeficientDefIndices;
            int worstIdx = snap.FullShield ? rep.WorstFillIdx : rep.WorstDefIdx;
            if (worstIdx < 0 || deficient.Count == 0) break;

            var worstVert = meshGame[worstIdx];
            var cands = new List<Vector3>(MaxPatchCands);
            for (int ri = 0; ri < searchRingsDeg.Length && cands.Count < MaxPatchCands; ri++)
            {
                double ringDeg = searchRingsDeg[ri];
                int azCount = ringDeg <= 0.0 ? 1 : 12;
                for (int k = 0; k < azCount && cands.Count < MaxPatchCands; k++)
                {
                    SVec3 dir = ringDeg <= 0.0
                        ? worstVert
                        : SphereMath.LatLonDir(ringDeg, 360.0 * k / azCount, worstVert);
                    var gridPos = GridSnapper.SnapFromDir(planet, new Vector3(dir.X, dir.Y, dir.Z));

                    bool dup = false;
                    for (int di = 0; di < cands.Count; di++)
                    {
                        if ((cands[di] - gridPos).sqrMagnitude < 0.01f) { dup = true; break; }
                    }
                    if (dup) continue;

                    if (!IsPositionClearForBatch(factory, gridPos, resolved, darkFogMode, darkFogAggroMarginM,
                            avoidPlantedVege, plantedVegeNoColliderPositions)) continue;
                    cands.Add(gridPos);
                }
            }
            if (cands.Count == 0) break;

            var defVerts = new SVec3[deficient.Count];
            for (int i = 0; i < deficient.Count; i++) defVerts[i] = meshGame[deficient[i]];

            var baseAll = BuildAllGameDirs();
            var baseRep = ATFieldSim.Evaluate(baseAll, defVerts, snap.PlanetRadius, snap.FieldK);
            long baseSubSum = snap.FullShield ? baseRep.FillSum : baseRep.DefSum;
            float baseWorst = snap.FullShield ? baseRep.WorstFillVal : baseRep.WorstDefVal;

            // 将候选塔置于 index 0（[cPos, ...baseAll]），避免因放在末尾被顺序 smax 人为抬高分数
            var trialAll = new SVec3[baseAll.Length + 1];
            System.Array.Copy(baseAll, 0, trialAll, 1, baseAll.Length);

            int bestIdx = -1;
            long bestSubSum = baseSubSum;
            float bestWorst = baseWorst;
            for (int ci = 0; ci < cands.Count; ci++)
            {
                var n = cands[ci].normalized;
                trialAll[0] = new SVec3(n.x, n.y, n.z);
                var tRep = ATFieldSim.Evaluate(trialAll, defVerts, snap.PlanetRadius, snap.FieldK);
                long subSum = snap.FullShield ? tRep.FillSum : tRep.DefSum;
                float worstVal = snap.FullShield ? tRep.WorstFillVal : tRep.WorstDefVal;
                if (subSum > bestSubSum || (subSum == bestSubSum && worstVal > bestWorst + 1e-4f))
                {
                    bestSubSum = subSum;
                    bestWorst = worstVal;
                    bestIdx = ci;
                }
            }

            if (bestIdx < 0 || (bestSubSum <= baseSubSum && bestWorst <= baseWorst + 1e-4f))
                break;

            var picked = cands[bestIdx];
            resolved.Add(picked);
            outcome.Dirs.Add(GameToSolver(picked.normalized));
            patched++;

            rep = EvaluateMultiOrder(BuildAllGameDirs(), meshGame);
            outcome.ExactFillRatio = rep.FillRatio;
            outcome.ExactDefenceRatio = rep.DefenceRatio;
            if (IsTargetReached(rep))
                break;
        }

        if (patched > 0)
        {
            Plugin.Log.LogInfo($"[ShieldPlanner] 落点补洞完成：+{patched} 盾（共 {resolved.Count} 盾），" +
                               $"实际落点多建造序最差 Shader 满盾 {rep.FillRatio * 100:F2}% / 防降落 {rep.DefenceRatio * 100:F2}%");
        }
        return patched;
    }

    /// <summary>
    /// 第二阶段：放置预建造。
    /// 地基已在放置前通过 <see cref="FoundationPaver.TryPaveNative"/> 委托游戏原生流程铺好。
    /// </summary>
    public static PlacementReport ExecuteResolvedPlacement(PlanetData planet, List<Vector3> resolvedPositions,
        int resolveFailCount, bool avoidPlantedVege, FoundationPaveResult? paveResult = null)
    {
        var report = new PlacementReport { Fail = resolveFailCount };
        var factory = planet.factory;
        if (factory == null) return report;

        if (paveResult.HasValue)
        {
            var pave = paveResult.Value;
            report.FoundationPaved = pave.Paved;
            report.FoundationsUsed = pave.FoundationsUsed;
            report.NetSandDelta = pave.SandDelta;
        }

        bool needWaterCount = !paveResult.HasValue || !paveResult.Value.Succeeded;

        for (int i = 0; i < resolvedPositions.Count; i++)
        {
            var pos = resolvedPositions[i];
            int pid = PrebuildPlacer.PlaceShield(factory, pos);
            if (pid > 0)
            {
                report.Ok++;
                if (needWaterCount && PrebuildPlacer.NeedsFoundation(planet, pos))
                    report.WaterCount++;
            }
            else
            {
                report.Fail++;
                var (lat, lon) = GridSnapper.ToLatLon(pos);
                Plugin.Log.LogWarning($"  [{i + 1}] 预建造添加失败 ({lat:F2}°, {lon:F2}°)");
            }
        }

        double fill = ShieldInfo.GetGlobeFillRatio(ShieldInfo.GetATField());
        double cov = ShieldInfo.GetGlobeDefenceCoverageRatio(ShieldInfo.GetATField());
        string foundationTip = report.FoundationPaved
            ? $" | 已自动铺地基（耗地基 {report.FoundationsUsed}" +
              (report.NetSandDelta != 0 ? $"，沙土 {report.NetSandDelta:+#;-#;0}" : "") + "）"
            : "";
        string waterTip = report.WaterCount > 0 ? $" | 其中 {report.WaterCount} 处位于水面/低地需手动补地基" : "";
        Plugin.Log.LogInfo($"[ShieldPlanner] 代拍完成：成功 {report.Ok}，失败 {report.Fail}" +
                           $"{foundationTip}{waterTip} | 当前游戏防降落覆盖 {cov * 100:F2}% / 球壳完整度(满盾) {fill * 100:F2}%" +
                           "（新塔建造充能后点「诊断」看最终）");
        return report;
    }

    /// <summary>主线程：求解器 Z-up 方向转回游戏 Y-up → 吸附到游戏格点 + 日志 + 可选放置。</summary>
    public static void Finalize(PlanetData planet, List<SVec3> dirs, bool place, out int ok, out int fail, out int waterCount,
        DarkFogAvoidMode darkFogMode = DarkFogAvoidMode.Ignore, float darkFogAggroMarginM = 8f,
        bool avoidPlantedVege = false, IReadOnlyList<UnityEngine.Vector3>? plantedVegeNoColliderPositions = null)
    {
        var factory = planet.factory;
        ok = 0;
        fail = 0;
        waterCount = 0;
        for (int i = 0; i < dirs.Count; i++)
        {
            var gameDir = SolverToGame(dirs[i]);
            var snap = GridSnapper.SnapFromDir(planet, gameDir);
            var (lat, lon) = GridSnapper.ToLatLon(snap);
            if (place)
            {
                int pid = PlaceWithFallback(factory, planet, snap, darkFogMode, darkFogAggroMarginM,
                    avoidPlantedVege, plantedVegeNoColliderPositions);
                if (pid > 0)
                {
                    ok++;
                    if (PrebuildPlacer.NeedsFoundation(planet, snap))
                        waterCount++;
                }
                else
                {
                    fail++;
                    Plugin.Log.LogWarning($"  [{i + 1}] 放置失败（含就近搜索）({lat:F2}°, {lon:F2}°)");
                }
            }
            else
            {
                Plugin.Log.LogInfo($"  {i + 1}. ({lat:F2}°, {lon:F2}°)");
            }
        }
        if (place)
        {
            double fill = ShieldInfo.GetGlobeFillRatio(ShieldInfo.GetATField());
            double cov = ShieldInfo.GetGlobeDefenceCoverageRatio(ShieldInfo.GetATField());
            string waterTip = waterCount > 0 ? $" | 其中 {waterCount} 处位于水面/低地需手动补地基" : "";
            Plugin.Log.LogInfo($"[ShieldPlanner] 代拍完成：成功 {ok}，失败 {fail}{waterTip} | " +
                               $"当前游戏防降落覆盖 {cov * 100:F2}% / 球壳完整度(满盾) {fill * 100:F2}%（新塔建造充能后点「诊断」看最终）");
        }
        else
            Plugin.Log.LogInfo($"[ShieldPlanner] 计划 {dirs.Count} 个护盾（坐标见上）");
    }
}
