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

        // ---- 阶段 0：初始覆盖源（已有护盾）----
        if (initialDirs != null && initialDirs.Length > 0)
        {
            var initBucket = new SphereBucketIndex(samples, 16);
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
            // 种子与已有护盾过近（<5°）→ 跳过（该位置已有覆盖源，不重复选点）
            var seedBucket = initialDirs != null && initialDirs.Length > 0
                ? new SphereBucketIndex(initialDirs, 16) : null;
            foreach (var s in seeds)
            {
                bool nearExisting = seedBucket != null && seedBucket.Query(s, 5.0).Count > 0;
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

        // 同步 uncovered
        for (int j = 0; j < uncovered.Length; j++) uncovered[j] = true;
        Array.Clear(nCov, 0, nCov.Length);
        foreach (int c in chosen)
        {
            var m = coverMasks[c];
            for (int j = 0; j < m.Length; j++)
                if (m[j]) { nCov[j] = true; uncovered[j] = false; }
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

        // ---- 结果 ----
        var result = new CoverResult();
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
