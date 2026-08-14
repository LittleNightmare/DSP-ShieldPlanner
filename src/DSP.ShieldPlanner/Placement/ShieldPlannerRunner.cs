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
    public SVec3[] MeshVerts = System.Array.Empty<SVec3>();      // 游戏物理网格判定点（单位向量，2617 个——阶段 7 复验补洞用）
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
        if (factory == null || planet == null)
        {
            Plugin.Log.LogWarning("[ShieldPlanner] 未在星球上（无工厂），无法规划。");
            return null;
        }

        // ⚠️ 防御性 clamp：cfg 可能被旧版滑条 bug 污染（0-100 原始值写入，如 BlockInflateDeg=53）→
        // 候选 0 个。任何来源的异常值在此拦截（2026-08-09 用户实测候选 0 根因）。
        double blockInflate = System.Math.Max(0.1, System.Math.Min(10.0, opt.BlockInflateDeg));
        double gridDeg = System.Math.Max(0.5, System.Math.Min(2.0, opt.GridDeg));
        int minBuildSize = System.Math.Max(1, System.Math.Min(10, opt.MinBuildSize));

        // 禁点：建筑（排除已有护盾）+ 可选矿脉
        var blocked = new List<Vector3>(FactoryScanner.ScanBuildings(factory, minBuildSize,
            new HashSet<int> { ShieldProtoId }));
        if (opt.BlockVeins)
        {
            foreach (var v in FactoryScanner.ScanVeins(factory))
                blocked.Add(v);
        }

        // 已有护盾 → 初始覆盖源（只补缺口）+ 位置并入禁点（不能重复放置）
        var existing = FactoryScanner.ScanExistingShields(factory, ShieldProtoId);
        blocked.AddRange(existing);

        // 诊断：真实覆盖数据（⚠️ 口径：填充度=充能进度，防御覆盖度=真实覆盖——必须分开打，
        // 用户曾把"填充度 99.24%"误读为"覆盖 99.24%"）
        var atf = ShieldInfo.GetATField();
        double fill = ShieldInfo.GetGlobeFillRatio(atf);
        double cov = ShieldInfo.GetGlobeDefenceCoverageRatio(atf);
        double? estAlpha = ShieldInfo.EstimateAlpha(atf);
        Plugin.Log.LogInfo($"[ShieldPlanner] 诊断：已有护盾 {existing.Count} 个，全球填充度 {fill * 100:F2}%（充能）" +
                           $"，防御覆盖度 {cov * 100:F2}%" +
                           $"（反推单塔 α ≈ {(estAlpha.HasValue ? estAlpha.Value.ToString("F2") : "数据不足")}°）");

        // 满盾 α：物理网格在场高度判定 → α = 2·asin((R+60.8)/(4R))（0.10.34+ 反编译 kFieldAltitude=60.8
        // + 社区实测校准：20 盾十二面体(37.33°) 100%、8 盾 51.39% 均吻合 α≈38°（400m 星球））
        // ⚠️ 2026-08-09 修复：必须传 planet.realRadius（此前无参调用恒用 R=200——sf=0.895 的星球
        // 实际半径 ~179 → α 应为 ~39° 而非 38.05°——求解 α 偏小 → 游戏 globeFillRatio 口径有真洞
        // （用户实测 21 盾 99.24% + 渲染缺块））
        double alpha = opt.AlphaDeg ?? (opt.FullShield ? ComputeFullAlpha(planet) : 52.0);
        Plugin.Log.LogInfo($"[ShieldPlanner] 星球 realRadius={planet.realRadius:F1}m（sf={planet.scale:F3}），" +
                           $"求解 α={alpha:F2}°");
        var snap = new PlanSnapshot
        {
            Alpha = alpha,
            FullShield = opt.FullShield,
            GridDeg = gridDeg,
            BlockInflateDeg = blockInflate,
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
        // 游戏物理网格判定点（护盾覆盖的官方判定顶点，模长 0.5 → 归一化到单位球）——
        // 阶段 7 用它复验补洞：求解器数学口径 100% ≠ 游戏网格 100%（母星 23 盾 99.8798% = 3 个网格顶点未覆盖）
        if (atf?.physicsMeshVertsOriginal != null)
        {
            var mv = atf.physicsMeshVertsOriginal;
            var mesh = new SVec3[mv.Length];
            for (int i = 0; i < mv.Length; i++)
            {
                var v = mv[i].normalized;
                mesh[i] = new SVec3(v.x, v.y, v.z);
            }
            snap.MeshVerts = mesh;
        }
        return snap;
    }

    /// <summary>
    /// 满盾覆盖角半径（度）：α = 2·asin((R + 60.8) / (4R))。
    /// 依据：shader 归一化距离 dist/(0.5·R_mesh·w) 覆盖边界 + kFieldAltitude=60.8 物理场高度
    /// （PlanetATField 反编译 0.10.34+）；社区实测（20盾100%、8盾51.39%）校准一致。
    /// </summary>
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

    /// <summary>后台线程：纯算法求解（不触碰任何 Unity API）。返回新护盾方向（单位向量）。
    /// ⚠️ 双方案：A=极限（当前 α，最少盾，数学口径理论 100%）；B=加强（方案 A + 按游戏网格薄弱顶点
    /// 动态补冗余，上限 6）。
    /// ⚠️ 口径诚实声明：这里的「网格覆盖%」是【角度近似】——把游戏 2617 个物理网格顶点归一化后
    /// 按角距 ≤α 判定，并非 shader 高度场的官方值；官方口径以 F12「防御覆盖度」为准。
    /// F10/F11 默认放置方案 B；方案 A 数字打进日志对比。</summary>
    public static List<SVec3> Compute(PlanSnapshot snap)
    {
        var samples = SphereMath.FibSphere(20000);
        // ⚠️ 2026-08-09 用户定案：求解采样纳入游戏物理网格判定点（2617 个）——
        // 游戏"覆盖%"按这些顶点判定；事后补洞是治标，求解采样含网格顶点 →
        // 让求解器直接优化到覆盖这些判定点（母星 23 盾 99.8798% 的根因在此）
        if (snap.MeshVerts.Length > 0)
        {
            var all = new SVec3[samples.Length + snap.MeshVerts.Length];
            System.Array.Copy(samples, all, samples.Length);
            System.Array.Copy(snap.MeshVerts, 0, all, samples.Length, snap.MeshVerts.Length);
            samples = all;
        }
        var candidates = SphereCoverSolver.BuildCandidates(snap.GridDeg, snap.Blocked, snap.BlockInflateDeg);
        Plugin.Log.LogInfo($"[ShieldPlanner] α={snap.Alpha:F1}° 候选 {candidates.Length} 个（判定采样 {samples.Length} 点，含游戏网格顶点 {snap.MeshVerts.Length}），后台求解中…");

        // 方案 A：极限（当前 α，最少盾——判定采样含网格顶点，尽量数学+网格双口径 100%）
        var resultA = SphereCoverSolver.Solve(candidates, samples, snap.Alpha,
            snap.FullShield ? "20" : "7", 8.0, snap.InitialShields);
        var comboA = new List<SVec3>(resultA.ChosenDirs);
        comboA.AddRange(snap.InitialShields);
        double verifyA = SphereCoverSolver.Verify(comboA.ToArray(), snap.Alpha, 41000);

        // 方案 B：加强 = 方案 A + 动态补冗余（网格判定点角度余量 <2° 的薄弱顶点，每簇补 1 个——
        // 数量由薄弱顶点数决定，非写死；上限 6 防极端。社区共识：99.98% 加 1-2 塔即 100%；
        // 母星约束场景 99.89% 需要 3 个，且要补在网格薄弱点而非"离盾最远"）
        var resultB = new CoverResult
        {
            Chosen = new List<int>(resultA.Chosen),
            ChosenDirs = new List<SVec3>(resultA.ChosenDirs),
            Coverage = resultA.Coverage,
            DebugHoles = resultA.DebugHoles,
        };
        var extras = FindWeakestMeshPoints(candidates, resultB.ChosenDirs, snap, 6, 2.0);
        if (extras.Count > 0)
            resultB.ChosenDirs.AddRange(extras);
        var comboB = new List<SVec3>(resultB.ChosenDirs);
        comboB.AddRange(snap.InitialShields);
        double verifyB = SphereCoverSolver.Verify(comboB.ToArray(), snap.Alpha, 41000);

        // 网格判定点复验（2617 个游戏物理网格顶点，角度近似口径——非官方 shader 值，
        // 官方口径以 F12 防御覆盖度为准）
        double meshCovA = MeshCoverage(comboA.ToArray(), snap);
        double meshCovB = MeshCoverage(comboB.ToArray(), snap);

        Plugin.Log.LogInfo($"[ShieldPlanner] 方案对比：A（极限，α={snap.Alpha:F1}°）→ {comboA.Count - snap.InitialShields.Length} 盾，" +
                           $"数学复验 {verifyA * 100:F4}% / 网格判定点(角度) {meshCovA * 100:F2}%；" +
                           $"B（加强，+{extras.Count} 冗余）→ {comboB.Count - snap.InitialShields.Length} 盾，" +
                           $"数学复验 {verifyB * 100:F4}% / 网格判定点(角度) {meshCovB * 100:F2}%。默认放置方案 B");

        // 诚实提示：即便角度口径也未 100% 时（薄弱顶点被禁点占满 / 冗余达上限），
        // 官方防御覆盖度必然更低——不要让用户误以为"放了就 100%"。
        if (meshCovB < 0.9999)
            Plugin.Log.LogWarning($"[ShieldPlanner] 注意：网格判定点(角度)覆盖仅 {meshCovB * 100:F2}%（未 100%）——" +
                                  "薄弱顶点附近候选被禁点占满或冗余达上限，游戏实际防御覆盖度会更低，以 F12 为准");

        // ⚠️ OpenCode 审查 P0-②：独立复验必须包含已有盾（组合覆盖）——之前只验新盾，
        // 日志 99.9951% 是"新盾单独覆盖"，与用户看到的官方覆盖%不是同一口径
        Plugin.Log.LogInfo($"[ShieldPlanner] 求解完成（方案B）：新增 {resultB.ChosenDirs.Count} 个护盾，" +
                           $"覆盖 {resultB.Coverage * 100:F2}%，独立复验（含已有盾）{verifyB * 100:F4}%");
        if (resultB.DebugHoles.Length > 0)
        {
            var sb = new System.Text.StringBuilder();
            int show = System.Math.Min(resultB.DebugHoles.Length, 5);
            for (int i = 0; i < show; i++)
            {
                var h = resultB.DebugHoles[i];
                double lat = System.Math.Asin(System.Math.Max(-1, System.Math.Min(1, h.Y / h.Length()))) * 180 / System.Math.PI;
                double lon = System.Math.Atan2(h.X, -h.Z) * 180 / System.Math.PI;   // 游戏经纬约定
                sb.Append($"({lat:F2}°,{lon:F2}°) ");
            }
            Plugin.Log.LogWarning($"[ShieldPlanner] 有 {resultB.DebugHoles.Length} 个微小洞未补（41000 采样口径，位置如: {sb}）" +
                                  "——洞在禁点区（建筑/已有盾边缘）时物理上无法放置，属已知限制");
        }
        return resultB.ChosenDirs;
    }

    /// <summary>找覆盖冗余最低的候选点（离所有已选盾+已有盾最远的位置）——方案 B 补冗余用。</summary>
    private static List<SVec3> FindLowestCoveragePoints(SVec3[] candidates, List<SVec3> chosen,
        SVec3[] initialShields, int count)
    {
        var ranked = new List<(double dist, SVec3 dir)>();
        foreach (var c in candidates)
        {
            double min = double.MaxValue;
            foreach (var d in chosen)
            {
                double ang = SphereMath.AngleDeg(c, d);
                if (ang < min) min = ang;
            }
            foreach (var d in initialShields)
            {
                double ang = SphereMath.AngleDeg(c, d);
                if (ang < min) min = ang;
            }
            if (min > 1e-6) ranked.Add((min, c));
        }
        ranked.Sort((a, b) => b.dist.CompareTo(a.dist));
        var result = new List<SVec3>();
        for (int i = 0; i < count && i < ranked.Count; i++)
            result.Add(ranked[i].dir);
        return result;
    }

    /// <summary>找"游戏网格覆盖余量不足"的顶点附近候选点（方案 B 动态补冗余用）——
    /// 游戏判定是高度场（融合球壳 >5m），网格顶点余量最小的位置 = 游戏最薄弱处。
    /// 余量 &lt; marginDeg 的顶点逐个补（距已补点 &lt;α 的薄弱点合并为同一簇——数量动态，上限 maxCount）。</summary>
    private static List<SVec3> FindWeakestMeshPoints(SVec3[] candidates, List<SVec3> dirs,
        PlanSnapshot snap, int maxCount, double marginDeg)
    {
        if (snap.MeshVerts.Length == 0)
            return FindLowestCoveragePoints(candidates, dirs, snap.InitialShields, maxCount);
        // 每个网格顶点：到最近盾的角距 → 覆盖余量 = α - min（越小越薄弱）
        var weakest = new List<(double margin, SVec3 vert)>();
        foreach (var m in snap.MeshVerts)
        {
            double min = double.MaxValue;
            foreach (var d in dirs)
            {
                double a = SphereMath.AngleDeg(m, d);
                if (a < min) min = a;
            }
            foreach (var d in snap.InitialShields)
            {
                double a = SphereMath.AngleDeg(m, d);
                if (a < min) min = a;
            }
            double margin = snap.Alpha - min;
            if (min < snap.Alpha && margin < marginDeg) weakest.Add((margin, m));   // 已覆盖但余量不足
        }
        weakest.Sort((a, b) => a.margin.CompareTo(b.margin));   // 余量最小在前
        var result = new List<SVec3>();
        var candBucket = new SphereBucketIndex(candidates, 32);
        foreach (var w in weakest)
        {
            if (result.Count >= maxCount) break;
            // 距已补点 <α 的薄弱顶点视为同一簇（一个补盾即可覆盖），跳过
            bool sameCluster = false;
            foreach (var r in result)
            {
                if (SphereMath.AngleDeg(r, w.vert) < snap.Alpha) { sameCluster = true; break; }
            }
            if (sameCluster) continue;
            SVec3? best = null;
            double bestDist = double.MaxValue;
            foreach (int idx in candBucket.Query(w.vert, snap.Alpha))
            {
                var c = candidates[idx];
                bool tooClose = false;
                foreach (var d in dirs)
                {
                    if (SphereMath.AngleDeg(c, d) < 2.0) { tooClose = true; break; }
                }
                if (tooClose) continue;
                double dg = SphereMath.AngleDeg(c, w.vert);
                if (dg < bestDist) { bestDist = dg; best = c; }
            }
            if (best != null) result.Add(best.Value);
        }
        return result;
    }

    /// <summary>游戏物理网格判定点覆盖率（0..1）——角度近似口径：把 2617 个判定顶点归一化后按
    /// 角距 ≤α 判定。⚠️ 非官方 shader 高度场口径；官方值以 F12「防御覆盖度」（globeDefenceCoveryRatio）为准。</summary>
    private static double MeshCoverage(SVec3[] dirs, PlanSnapshot snap)
    {
        if (snap.MeshVerts.Length == 0 || dirs.Length == 0) return 0.0;
        int covered = 0;
        foreach (var m in snap.MeshVerts)
        {
            bool ok = false;
            foreach (var d in dirs)
            {
                if (SphereMath.AngleDeg(m, d) <= snap.Alpha) { ok = true; break; }
            }
            if (ok) covered++;
        }
        return (double)covered / snap.MeshVerts.Length;
    }

    /// <summary>主线程：吸附到游戏格点 + 日志 + 可选放置。返回成功/失败计数（完成提示用）。</summary>
    public static void Finalize(PlanetData planet, List<SVec3> dirs, bool place, out int ok, out int fail)
    {
        var factory = planet.factory;
        ok = 0;
        fail = 0;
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
            // 代拍闭环：读防御覆盖度（⚠️ 口径：此前误读填充度=充能进度，用户把"填充度 99.24%"当覆盖——已修正）
            double fill = ShieldInfo.GetGlobeFillRatio(ShieldInfo.GetATField());
            double cov = ShieldInfo.GetGlobeDefenceCoverageRatio(ShieldInfo.GetATField());
            Plugin.Log.LogInfo($"[ShieldPlanner] 代拍完成：成功 {ok}，失败 {fail} | " +
                               $"防御覆盖度 {cov * 100:F2}%（全球填充度 {fill * 100:F2}% 充能中，F12 可看最终）");
        }
        else
            Plugin.Log.LogInfo($"[ShieldPlanner] 计划 {dirs.Count} 个护盾（坐标见上）");
    }
}
