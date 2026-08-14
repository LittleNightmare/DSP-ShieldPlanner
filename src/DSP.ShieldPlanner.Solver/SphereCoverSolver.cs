using System;
using System.Collections.Generic;


namespace DSP.ShieldPlanner.Solver;

/// <summary>求解结果。</summary>
public sealed class CoverResult
{
    /// <summary>选中的候选点索引（对应输入 candidates 数组）。</summary>
    public List<int> Chosen = new();
    /// <summary>优化网格上的覆盖率 0..1。</summary>
    public double Coverage;
    /// <summary>选中点的方向向量。</summary>
    public List<SVec3> ChosenDirs = new();
    /// <summary>调试：因与已有护盾过近而跳过的种子数。</summary>
    public int DebugSkippedSeeds;

    /// <summary>调试：密集采样收尾后仍未覆盖的洞（41000 采样点方向；诊断洞在禁点区还是算法洞）。</summary>
    public SVec3[] DebugHoles = System.Array.Empty<SVec3>();
}

/// <summary>
/// 球面覆盖求解器：种子布局 → 种子修复 → 松弛 → 贪心补漏 → 删除测试。
/// 纯 C# 实现，不依赖游戏 API，可脱离游戏单测。
/// </summary>
public static class SphereCoverSolver
{
    /// <summary>
    /// 求解球面覆盖。
    /// </summary>
    /// <param name="candidates">候选放置点（单位向量）。</param>
    /// <param name="samples">判定采样点（单位向量，Fibonacci 均匀）。</param>
    /// <param name="alphaDeg">覆盖角半径(度)。</param>
    /// <param name="seedName">种子布局："7"/"8"/"20"/null=纯贪心。</param>
    /// <param name="seedRepairDeg">种子被禁后的邻域搜索半径(度)。</param>
    /// <param name="initialDirs">初始覆盖源（已有护盾方向，单位向量）；其覆盖计入已覆盖，只补缺口。</param>
    public static CoverResult Solve(SVec3[] candidates, SVec3[] samples, double alphaDeg,
        string? seedName = null, double seedRepairDeg = 8.0, SVec3[]? initialDirs = null)
    {
        float r = SphereMath.ChordOf(alphaDeg);
        var bucket = new SphereBucketIndex(samples, 3);

        // 每个候选点覆盖的采样点索引
        var coverLists = new List<int>[candidates.Length];
        for (int i = 0; i < candidates.Length; i++)
            coverLists[i] = bucket.Query(candidates[i], alphaDeg);

        var coverMasks = new bool[candidates.Length][];
        for (int i = 0; i < candidates.Length; i++)
        {
            var m = new bool[samples.Length];
            foreach (int j in coverLists[i]) m[j] = true;
            coverMasks[i] = m;
        }

        var uncovered = new bool[samples.Length];
        for (int j = 0; j < uncovered.Length; j++) uncovered[j] = true;
        var chosen = new List<int>();
        var nCov = new bool[samples.Length];
        SphereBucketIndex? initBucket = null;   // 阶段 0 建桶；阶段 3 同步时还要用（已有盾覆盖不能丢）

        // ---- 阶段 0：初始覆盖源（已有护盾）----
        if (initialDirs != null && initialDirs.Length > 0)
        {
            initBucket = new SphereBucketIndex(samples, 16);
            foreach (var dir in initialDirs)
            {
                foreach (int j in initBucket.Query(dir, alphaDeg))
                {
                    nCov[j] = true;
                    uncovered[j] = false;
                }
            }
        }

        int GainOf(int c)
        {
            int g = 0;
            var m = coverMasks[c];
            for (int j = 0; j < m.Length; j++)
                if (m[j] && uncovered[j]) g++;
            return g;
        }

        // ---- 阶段 1+2：种子 + 修复 ----
        int skippedSeeds = 0;
        if (seedName != null)
        {
            SVec3[] seeds = seedName switch
            {
                "7" => Seeds.Seven(),
                "8" => Seeds.Eight(),
                "20" => Seeds.Twenty(),
                _ => throw new ArgumentException($"未知种子布局: {seedName}"),
            };
            var candBucket = new SphereBucketIndex(candidates, 3);
            // 种子被已有护盾覆盖（距离 < α，该区域覆盖已由已有盾提供）→ 跳过，不重复选点。
            // ⚠️ 历史教训：曾用 <5° 位置重合判定，已有盾覆盖（19%~38% 球面）转化不成新盾数量节省——
            // 用户实测质疑后改为覆盖判定（2026-08-09）：已有 1 盾应至少省 1 个新盾。
            var seedBucket = initialDirs != null && initialDirs.Length > 0
                ? new SphereBucketIndex(initialDirs, 16) : null;
            foreach (var s in seeds)
            {
                bool nearExisting = seedBucket != null && seedBucket.Query(s, alphaDeg).Count > 0;
                if (nearExisting) { skippedSeeds++; continue; }
                // 最近候选（吸附）
                int best = -1;
                float bestD = float.MaxValue;
                var nearAll = candBucket.Query(s, seedRepairDeg);
                foreach (int c in nearAll)
                {
                    float d = SVec3.DistanceSquared(candidates[c], s);
                    if (d < bestD) { bestD = d; best = c; }
                }
                if (best < 0 || GainOf(best) == 0)
                {
                    // 最近点被禁/失效 → 邻域内增益最大替代
                    best = -1;
                    int bestGain = 0;
                    foreach (int c in nearAll)
                    {
                        if (chosen.Contains(c)) continue;
                        int g = GainOf(c);
                        if (g > bestGain) { bestGain = g; best = c; }
                    }
                }
                if (best >= 0 && GainOf(best) > 0 && !chosen.Contains(best))
                {
                    chosen.Add(best);
                    var m = coverMasks[best];
                    for (int j = 0; j < m.Length; j++)
                        if (m[j]) { nCov[j] = true; uncovered[j] = false; }
                }
            }
        }

        // ---- 阶段 3：松弛优化（先于贪心，回收吸附误差）----
        bool improved = true;
        var stree = new SphereBucketIndex(candidates, 2);
        while (improved)
        {
            improved = false;
            bool[] curCov = new bool[samples.Length];
            foreach (int c in chosen)
            {
                var m = coverMasks[c];
                for (int j = 0; j < m.Length; j++) if (m[j]) curCov[j] = true;
            }
            for (int i = 0; i < chosen.Count; i++)
            {
                int c = chosen[i];
                // 去掉 c 后仍未覆盖的集合
                var others = new bool[samples.Length];
                for (int j = 0; j < samples.Length; j++) others[j] = curCov[j] && !coverMasks[c][j];
                int bestAlt = c;
                int bestCnt = 0;
                for (int j = 0; j < samples.Length; j++)
                    if (coverMasks[c][j] && !others[j]) bestCnt++;
                var near = stree.Query(candidates[c], 3.0);
                foreach (int alt in near)
                {
                    if (chosen.Contains(alt)) continue;
                    int cnt = 0;
                    var m = coverMasks[alt];
                    for (int j = 0; j < m.Length; j++)
                        if (m[j] && !others[j]) cnt++;
                    if (cnt > bestCnt) { bestCnt = cnt; bestAlt = alt; }
                }
                if (bestAlt != c)
                {
                    chosen[i] = bestAlt;
                    improved = true;
                    // 重算 curCov
                    Array.Clear(curCov, 0, curCov.Length);
                    foreach (int c2 in chosen)
                    {
                        var m = coverMasks[c2];
                        for (int j = 0; j < m.Length; j++) if (m[j]) curCov[j] = true;
                    }
                }
            }
        }

        // 同步 uncovered（⚠️ OpenCode 审查 P0-①：必须把已有盾覆盖（阶段 0 标记）合并回去——
        // 否则贪心/删除测试只认新盾，会在已有盾覆盖区重复加点/误删）
        for (int j = 0; j < uncovered.Length; j++) uncovered[j] = true;
        Array.Clear(nCov, 0, nCov.Length);
        foreach (int c in chosen)
        {
            var m = coverMasks[c];
            for (int j = 0; j < m.Length; j++)
                if (m[j]) { nCov[j] = true; uncovered[j] = false; }
        }
        if (initialDirs != null && initialDirs.Length > 0 && initBucket != null)
            foreach (var dir in initialDirs)
                foreach (int j in initBucket.Query(dir, alphaDeg))
                {
                    nCov[j] = true;
                    uncovered[j] = false;
                }

        // ---- 阶段 4：贪心补漏（活跃候选池）----
        var active = new List<int>();
        for (int i = 0; i < candidates.Length; i++) active.Add(i);
        while (true)
        {
            bool any = false;
            for (int j = 0; j < uncovered.Length; j++) if (uncovered[j]) { any = true; break; }
            if (!any) break;

            int best = -1, bestGain = 0;
            var keep = new List<int>();
            foreach (int c in active)
            {
                int g = 0;
                var m = coverMasks[c];
                for (int j = 0; j < m.Length; j++)
                    if (m[j] && uncovered[j]) g++;
                if (g > 0)
                {
                    keep.Add(c);
                    if (g > bestGain) { bestGain = g; best = c; }
                }
            }
            active = keep;
            if (bestGain == 0) break;
            chosen.Add(best);
            var mm = coverMasks[best];
            for (int j = 0; j < mm.Length; j++)
                if (mm[j]) { nCov[j] = true; uncovered[j] = false; }
        }

        // ---- 阶段 5：删除测试 ----
        bool removed = true;
        while (removed)
        {
            removed = false;
            for (int i = chosen.Count - 1; i >= 0; i--)
            {
                bool full = true;
                var trial = new bool[samples.Length];
                for (int j = 0; j < chosen.Count; j++)
                {
                    if (j == i) continue;
                    var m = coverMasks[chosen[j]];
                    for (int k = 0; k < m.Length; k++) if (m[k]) trial[k] = true;
                }
                for (int k = 0; k < trial.Length; k++)
                    if (!trial[k]) { full = false; break; }
                if (full)
                {
                    chosen.RemoveAt(i);
                    removed = true;
                }
            }
        }

        // ---- 阶段 6：密集采样收尾补洞（仅已有盾场景）----
        var result = new CoverResult();   // 提前声明（阶段 6 要写 DebugHoles）
        // 求解覆盖判定用 samples（20000 点），独立复验 41000 点更密——省盾场景（种子跳过+替代）
        // 分布偏离理想布局时，20000 判定"已覆盖"但 41000 下有微小洞（用户实测 99.99%）。
        // 此处用 41000 点复验口径补洞到 100%。反向查询（从未覆盖点找候选），开销毫秒级。
        // ⚠️ 仅 initialDirs 非空时启用：无已有盾场景（黄金 20 盾 100%、30° 测试 99.96% 已达标）
        // 不强制补洞，避免盾数暴涨（回归基线稳定）。
        if (initialDirs != null && initialDirs.Length > 0)
        {
            var fine = SphereMath.FibSphere(41000);
            var fineBucket = new SphereBucketIndex(fine, 8);
            var fineCov = new bool[fine.Length];
            if (initialDirs != null)
                foreach (var dir in initialDirs)
                    foreach (int j in fineBucket.Query(dir, alphaDeg)) fineCov[j] = true;
            foreach (int c in chosen)
                foreach (int j in fineBucket.Query(candidates[c], alphaDeg)) fineCov[j] = true;

            var fineCand = new SphereBucketIndex(candidates, 8);
            while (true)
            {
                // 收集所有未覆盖点（全局扫描——原实现只查第一个洞，洞在禁点区时直接放弃，
                // 后续洞也不补了（用户实测 99.9951%））
                var holes = new List<int>();
                for (int j = 0; j < fineCov.Length; j++)
                    if (!fineCov[j]) holes.Add(j);
                if (holes.Count == 0) break;
                int best = -1, bestGain = 0;
                foreach (int hole in holes)
                {
                    foreach (int c in fineCand.Query(fine[hole], alphaDeg))
                    {
                        if (chosen.Contains(c)) continue;
                        int g = 0;
                        foreach (int j in fineBucket.Query(candidates[c], alphaDeg))
                            if (!fineCov[j]) g++;
                        if (g > bestGain) { bestGain = g; best = c; }
                    }
                }
                if (best < 0 || bestGain == 0) break;   // 无候选可补（洞全在禁点区，物理上无法放置）
                chosen.Add(best);
                foreach (int j in fineBucket.Query(candidates[best], alphaDeg)) fineCov[j] = true;
            }
            // 记录仍未覆盖的洞（诊断：Runner 日志打印经纬度，定位是禁点区洞还是算法洞）
            var holes2 = new List<SVec3>();
            for (int j = 0; j < fineCov.Length; j++)
                if (!fineCov[j]) holes2.Add(fine[j]);
            result.DebugHoles = holes2.ToArray();
        }

        // ---- 结果 ----
        result.DebugSkippedSeeds = skippedSeeds;
        int covered = 0;
        foreach (int c in chosen)
        {
            result.Chosen.Add(c);
            result.ChosenDirs.Add(candidates[c]);
            var m = coverMasks[c];
            for (int j = 0; j < m.Length; j++) if (m[j]) nCov[j] = true;
        }
        for (int j = 0; j < nCov.Length; j++) if (nCov[j]) covered++;
        result.Coverage = (double)covered / samples.Length;
        return result;
    }

    /// <summary>独立验证：用不同规模的 Fibonacci 采样复验覆盖率。</summary>
    public static double Verify(SVec3[] chosenDirs, double alphaDeg, int nIndep)
    {
        var indep = SphereMath.FibSphere(nIndep);
        var bucket = new SphereBucketIndex(indep, 3);
        var covered = new bool[indep.Length];
        foreach (var c in chosenDirs)
        {
            foreach (int j in bucket.Query(c, alphaDeg)) covered[j] = true;
        }
        int n = 0;
        for (int j = 0; j < covered.Length; j++) if (covered[j]) n++;
        return (double)n / indep.Length;
    }

    /// <summary>构建经纬网格候选点，剔除禁点膨胀区。</summary>
    public static SVec3[] BuildCandidates(double gridDeg, SVec3[] blocked, double inflateDeg)
    {
        var list = new List<SVec3>();
        // 禁点分桶：O(候选×禁点) → O(候选)，传送带密集星球（几十万禁点）不卡
        SphereBucketIndex? bIdx = blocked.Length > 0 ? new SphereBucketIndex(blocked, 16) : null;
        for (double lat = -90; lat <= 90 + 1e-9; lat += gridDeg)
        {
            for (double lon = 0; lon < 360 - 1e-9; lon += gridDeg)
            {
                var v = SphereMath.LatLon(lat, lon);
                if (bIdx != null && bIdx.Query(v, inflateDeg).Count > 0) continue;
                list.Add(v);
            }
        }
        return list.ToArray();
    }
}
