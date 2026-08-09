using System.Collections.Generic;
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
    /// <summary>建筑禁点最小占地（1=全部含传送带/分拣器/电线杆——护盾 3×3 不压任何建筑；2=只算中型以上）。</summary>
    public int MinBuildSize = 1;
    /// <summary>是否把矿脉当禁点。</summary>
    public bool BlockVeins = false;
    /// <summary>矿脉禁点膨胀(度)。</summary>
    public double VeinInflateDeg = 3.0;
    /// <summary>候选网格间隔(度)。</summary>
    public double GridDeg = 1.0;
    /// <summary>禁点膨胀(度)。</summary>
    public double BlockInflateDeg = 1.5;
    /// <summary>蓝图自带地基：true=尝试 reformData.rects（全球蓝图下会自动降级为 false 并警告）；
    /// false（默认）=不带地基，粘贴时游戏原生补（BuildingNeedReform + Shift+F）。
    /// ⚠️ 全球蓝图（多 area）与自带地基在游戏机制上不兼容（rect 必跨经度格数变化线 →
    /// BlueprintAreaCrossTropic"被子回归线分割"），社区全球蓝图因此全都不带地基。</summary>
    public bool BlueprintReform = false;
}

/// <summary>
/// 主线程快照：把游戏数据（禁点/已有护盾）转成纯数据，供后台线程计算。
/// Unity 对象只能在主线程访问，因此快照在主线程完成。
/// </summary>
public sealed class PlanSnapshot
{
    public SVec3[] Blocked = System.Array.Empty<SVec3>();   // 禁点（单位向量）
    public SVec3[] InitialShields = System.Array.Empty<SVec3>();  // 已有护盾（单位向量，作为初始覆盖源）
    public double Alpha;
    public bool FullShield;
    public double GridDeg;
    public double BlockInflateDeg;

    // 诊断信息
    public int BuildingBlockCount;
    public int VeinBlockCount;
    public int ExistingShieldCount;
    public double GlobeFillRatio;
    public double? EstimatedAlpha;

    // 求解期间建造变化检测（落地前对比）
    public int EntityCursor;
    public int PrebuildCursor;
}

/// <summary>
/// 主流程：主线程快照 → 后台线程求解 → 主线程落地（吸附/放置）。
/// </summary>
public static class ShieldPlannerRunner
{
    public const int ShieldProtoId = 3008;   // 行星护盾发生器

    /// <summary>主线程：快照星球数据 + 输出护盾诊断（真实覆盖% 反推 α）。</summary>
    public static PlanSnapshot? Snapshot(PlannerOptions opt)
    {
        var planet = GameMain.localPlanet;
        var factory = planet?.factory;
        if (factory == null)
        {
            Plugin.Log.LogWarning("[ShieldPlanner] 未在星球上（无工厂），无法规划。");
            return null;
        }

        // 禁点：建筑（排除已有护盾）+ 可选矿脉
        var blocked = new List<Vector3>(FactoryScanner.ScanBuildings(factory, opt.MinBuildSize,
            new HashSet<int> { ShieldProtoId }));
        if (opt.BlockVeins)
        {
            foreach (var v in FactoryScanner.ScanVeins(factory))
                blocked.Add(v);
        }

        // 已有护盾 → 初始覆盖源（只补缺口）+ 位置并入禁点（不能重复放置）
        var existing = FactoryScanner.ScanExistingShields(factory, ShieldProtoId);
        blocked.AddRange(existing);

        // 诊断：真实覆盖数据
        var atf = ShieldInfo.GetATField();
        double fill = ShieldInfo.GetGlobeFillRatio(atf);
        double? estAlpha = ShieldInfo.EstimateAlpha(atf);
        Plugin.Log.LogInfo($"[ShieldPlanner] 诊断：已有护盾 {existing.Count} 个，官方覆盖% {fill * 100:F3}%，" +
                           $"反推单塔 α ≈ {(estAlpha.HasValue ? estAlpha.Value.ToString("F2") : "数据不足")}°");

        // 满盾 α：物理网格在场高度判定 → α = 2·asin((R+60.8)/(4R))（0.10.34+ 反编译 kFieldAltitude=60.8
        // + 社区实测校准：20 盾十二面体(37.33°) 100%、8 盾 51.39% 均吻合 α≈38°（400m 星球））
        double alpha = opt.AlphaDeg ?? (opt.FullShield ? ComputeFullAlpha() : 52.0);
        var snap = new PlanSnapshot
        {
            Alpha = alpha,
            FullShield = opt.FullShield,
            GridDeg = opt.GridDeg,
            BlockInflateDeg = opt.BlockInflateDeg,
            BuildingBlockCount = blocked.Count - (opt.BlockVeins ? FactoryScanner.ScanVeins(factory).Count : 0),
            VeinBlockCount = opt.BlockVeins ? FactoryScanner.ScanVeins(factory).Count : 0,
            ExistingShieldCount = existing.Count,
            GlobeFillRatio = fill,
            EstimatedAlpha = estAlpha,
            EntityCursor = factory.entityCursor,
            PrebuildCursor = factory.prebuildCursor,
        };
        var b = new SVec3[blocked.Count];
        for (int i = 0; i < blocked.Count; i++)
            b[i] = new SVec3(blocked[i].x, blocked[i].y, blocked[i].z);
        snap.Blocked = b;
        var ex = new SVec3[existing.Count];
        for (int i = 0; i < existing.Count; i++)
            ex[i] = new SVec3(existing[i].x, existing[i].y, existing[i].z);
        snap.InitialShields = ex;
        return snap;
    }

    /// <summary>
    /// 满盾覆盖角半径（度）：α = 2·asin((R + 60.8) / (4R))。
    /// 依据：shader 归一化距离 dist/(0.5·R_mesh·w) 覆盖边界 + kFieldAltitude=60.8 物理场高度
    /// （PlanetATField 反编译 0.10.34+）；社区实测（20盾100%、8盾51.39%）校准一致。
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
    /// 放置护盾，失败时就近螺旋搜索（角距递增 0.5°~2°）找可建格点。
    /// 覆盖判定的微小偏差由 α 余量吸收；返回 prebuild id，全部失败返回负值。
    /// </summary>
    private static int PlaceWithFallback(PlanetFactory factory, PlanetData planet, UnityEngine.Vector3 snap)
    {
        int pid = PrebuildPlacer.PlaceShield(factory, snap);
        if (pid > 0) return pid;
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
                pid = PrebuildPlacer.PlaceShield(factory, gridPos);
                if (pid > 0) return pid;
            }
        }
        return pid;
    }

    /// <summary>后台线程：纯算法求解（不触碰任何 Unity API）。返回新护盾方向（单位向量）。</summary>
    public static List<SVec3> Compute(PlanSnapshot snap)
    {
        var samples = SphereMath.FibSphere(20000);
        var candidates = SphereCoverSolver.BuildCandidates(snap.GridDeg, snap.Blocked, snap.BlockInflateDeg);
        Plugin.Log.LogInfo($"[ShieldPlanner] α={snap.Alpha:F1}° 候选 {candidates.Length} 个，后台求解中…");
        var result = SphereCoverSolver.Solve(candidates, samples, snap.Alpha,
            snap.FullShield ? "20" : "7", 8.0, snap.InitialShields);
        double verify = SphereCoverSolver.Verify(result.ChosenDirs.ToArray(), snap.Alpha, 41000);
        Plugin.Log.LogInfo($"[ShieldPlanner] 求解完成：新增 {result.Chosen.Count} 个护盾，" +
                           $"覆盖 {result.Coverage * 100:F2}%，独立复验 {verify * 100:F4}%");
        return result.ChosenDirs;
    }

    /// <summary>主线程：吸附到游戏格点 + 日志 + 可选放置。</summary>
    public static void Finalize(PlanetData planet, List<SVec3> dirs, bool place)
    {
        var factory = planet.factory;
        int ok = 0, fail = 0;
        for (int i = 0; i < dirs.Count; i++)
        {
            var dir = new UnityEngine.Vector3(dirs[i].X, dirs[i].Y, dirs[i].Z);
            var snap = GridSnapper.SnapFromDir(planet, dir);
            var (lat, lon) = GridSnapper.ToLatLon(snap);
            if (place)
            {
                // 正常放置逻辑：预建造入队，材料由游戏处理（不足挂起，到位后无人机自动建）
                // 容错：目标点不可建（地形/岩浆/矿/被占）时，就近螺旋搜索附近格点
                int pid = PlaceWithFallback(factory, planet, snap);
                if (pid > 0) ok++;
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
            // 代拍闭环：放置后读官方覆盖%（充能完成后才是最终值，此处为即时值）
            double fill = ShieldInfo.GetGlobeFillRatio(ShieldInfo.GetATField());
            Plugin.Log.LogInfo($"[ShieldPlanner] 代拍完成：成功 {ok}，失败 {fail} | 官方覆盖% {fill * 100:F2}% " +
                               $"(未充能完成则偏低，Ctrl+Shift+F12 可读最终值)");
        }
        else
            Plugin.Log.LogInfo($"[ShieldPlanner] 计划 {dirs.Count} 个护盾（坐标见上）");
    }
}
