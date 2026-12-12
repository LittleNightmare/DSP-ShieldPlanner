using System;
using System.Collections.Generic;
using System.Threading;


namespace DSP.ShieldPlanner.Solver;

/// <summary>独立禁区（单位向量中心 + 各自膨胀角半径，用于黑雾核心/引怪圈等变半径禁区）。</summary>
public readonly struct BlockedZone
{
    public readonly SVec3 Dir;
    public readonly double RadiusDeg;

    public BlockedZone(SVec3 dir, double radiusDeg)
    {
        Dir = dir;
        RadiusDeg = radiusDeg;
    }
}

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
/// 内存布局：候选 × 采样覆盖关系用【平铺 ulong 位块】表示（1 bit/采样点）。
/// ⚠️ 2026-08-16 OOM 修复：原 bool[][] + List<int>[] 在 26 万候选（α=52°+低膨胀+0.5° 网格）
/// 时构建期峰值 ~10GB，游戏进程直接 Out of memory；位打包后同场景 ~0.75GB 且构建零分配
/// （复用 QueryInto 缓冲区，不产生海量临时 List）。
/// </summary>
public static class SphereCoverSolver
{
    /// <summary>采样点按 64 位分块所需的块数。</summary>
    private static int Words(int sampleCount) => (sampleCount + 63) >> 6;

    /// <summary>SWAR 位计数（netstandard2.0 无 BitOperations）。</summary>
    private static int PopCount(ulong x)
    {
        x = x - ((x >> 1) & 0x5555555555555555UL);
        x = (x & 0x3333333333333333UL) + ((x >> 2) & 0x3333333333333333UL);
        x = (x + (x >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
        return (int)((x * 0x0101010101010101UL) >> 56);
    }

    /// <summary>
    /// 求解球面覆盖。
    /// </summary>
    /// <param name="candidates">候选放置点（单位向量）。</param>
    /// <param name="samples">判定采样点（单位向量，Fibonacci 均匀）。</param>
    /// <param name="alphaDeg">覆盖角半径(度)。</param>
    /// <param name="seedName">种子布局："7"/"8"/"20"/null=纯贪心。</param>
    /// <param name="seedRepairDeg">种子被禁后的邻域搜索半径(度)。</param>
    /// <param name="initialDirs">初始覆盖源（已有护盾方向，单位向量）；其覆盖计入已覆盖，只补缺口。</param>
    /// <param name="ct">协作式取消令牌。</param>
    public static CoverResult Solve(SVec3[] candidates, SVec3[] samples, double alphaDeg,
        string? seedName = null, double seedRepairDeg = 8.0, SVec3[]? initialDirs = null,
        CancellationToken ct = default)
    {
        int words = Words(samples.Length);
        var bucket = new SphereBucketIndex(samples, 3);

        // 每个候选点覆盖的采样点掩码：平铺单块 ulong[候选数 × 块数]。
        // 直接桶查询填位（复用 scratch，零分配），不建 coverLists——它是旧 OOM 的另一半来源。
        var masks = new ulong[candidates.Length * words];
        var scratch = new List<int>();
        for (int i = 0; i < candidates.Length; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            scratch.Clear();
            bucket.QueryInto(candidates[i], alphaDeg, scratch);
            int b = i * words;
            foreach (int j in scratch) masks[b + (j >> 6)] |= 1UL << (j & 63);
        }

        var uncovered = new ulong[words];
        for (int w = 0; w < words; w++) uncovered[w] = ~0UL;
        // 末块超出 samples.Length 的假位必须清 0，否则被当作永不覆盖的洞（贪心无法收敛）
        int tail = samples.Length & 63;
        if (tail != 0) uncovered[words - 1] &= (1UL << tail) - 1UL;

        var chosen = new List<int>();
        var nCov = new ulong[words];

        // ---- 阶段 0：初始覆盖源（已有护盾）----
        var initMask = new ulong[words];      // 持久化记录已有盾覆盖掩码（阶段 3/5 必须合并，否则会丢已有盾）
        if (initialDirs != null && initialDirs.Length > 0)
        {
            var initBucket = new SphereBucketIndex(samples, 16);
            var initScratch = new List<int>();
            foreach (var dir in initialDirs)
            {
                ct.ThrowIfCancellationRequested();
                initScratch.Clear();
                initBucket.QueryInto(dir, alphaDeg, initScratch);
                foreach (int j in initScratch)
                {
                    int w = j >> 6;
                    ulong bit = 1UL << (j & 63);
                    initMask[w] |= bit;
                    nCov[w] |= bit;
                    uncovered[w] &= ~bit;
                }
            }
        }

        int GainOf(int i)
        {
            int b = i * words;
            int g = 0;
            for (int w = 0; w < words; w++)
                g += PopCount(masks[b + w] & uncovered[w]);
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
                ct.ThrowIfCancellationRequested();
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
                    int b = best * words;
                    for (int w = 0; w < words; w++)
                    {
                        ulong m = masks[b + w];
                        nCov[w] |= m;
                        uncovered[w] &= ~m;
                    }
                }
            }
        }

        // ---- 阶段 3：松弛优化（先于贪心，回收吸附误差；始终计入已有盾 initMask）----
        bool improved = true;
        var stree = new SphereBucketIndex(candidates, 2);
        var others = new ulong[words];
        while (improved)
        {
            improved = false;
            for (int i = 0; i < chosen.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                int c = chosen[i];
                // 其余新盾 + 已有盾合并为 others（修复：旧 curCov & ~masks[c] 既丢已有盾又清重叠位）
                Array.Copy(initMask, others, words);
                for (int j = 0; j < chosen.Count; j++)
                {
                    if (j == i) continue;
                    int jb = chosen[j] * words;
                    for (int w = 0; w < words; w++) others[w] |= masks[jb + w];
                }
                int cb = c * words;
                int bestAlt = c;
                int bestCnt = 0;
                for (int w = 0; w < words; w++)
                    bestCnt += PopCount(masks[cb + w] & ~others[w]);
                var near = stree.Query(candidates[c], 3.0);
                foreach (int alt in near)
                {
                    if (chosen.Contains(alt)) continue;
                    int cnt = 0;
                    int ab = alt * words;
                    for (int w = 0; w < words; w++)
                        cnt += PopCount(masks[ab + w] & ~others[w]);
                    if (cnt > bestCnt) { bestCnt = cnt; bestAlt = alt; }
                }
                if (bestAlt != c)
                {
                    chosen[i] = bestAlt;
                    improved = true;
                }
            }
        }

        // 同步 uncovered（新盾 chosen + 已有盾 initMask）
        for (int w = 0; w < words; w++)
        {
            ulong m = initMask[w];
            nCov[w] = m;
            uncovered[w] = ~m;
        }
        if (tail != 0) uncovered[words - 1] &= (1UL << tail) - 1UL;
        foreach (int c in chosen)
        {
            int b = c * words;
            for (int w = 0; w < words; w++)
            {
                ulong m = masks[b + w];
                nCov[w] |= m;
                uncovered[w] &= ~m;
            }
        }

        // ---- 阶段 4：贪心补漏（活跃候选池）----
        var active = new List<int>();
        for (int i = 0; i < candidates.Length; i++) active.Add(i);
        // 剩余未覆盖采样点计数（贪心提前终止判据：某候选一次覆盖全部剩余 → 立即结束）
        int uncoveredCount = 0;
        for (int w = 0; w < words; w++) uncoveredCount += PopCount(uncovered[w]);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            bool any = false;
            for (int w = 0; w < words; w++) if (uncovered[w] != 0) { any = true; break; }
            if (!any) break;

            int best = -1, bestGain = 0;
            var keep = new List<int>();
            int iter = 0;
            foreach (int c in active)
            {
                if ((iter++ & 1023) == 0) ct.ThrowIfCancellationRequested();
                int g = GainOf(c);
                if (g > 0)
                {
                    keep.Add(c);
                    if (g > bestGain)
                    {
                        bestGain = g;
                        best = c;
                        if (bestGain >= uncoveredCount) break;   // 已是最优（不可能更高）
                    }
                }
            }
            active = keep;
            if (bestGain == 0) break;
            chosen.Add(best);
            int bb = best * words;
            for (int w = 0; w < words; w++)
            {
                ulong m = masks[bb + w];
                nCov[w] |= m;
                uncovered[w] &= ~m;
            }
            uncoveredCount -= bestGain;
        }

        // ---- 阶段 5：删除测试（必须合并已有盾 initMask，否则已有盾覆盖区内的冗余新盾永远删不掉）----
        bool removed = true;
        var trial = new ulong[words];
        while (removed)
        {
            removed = false;
            for (int i = chosen.Count - 1; i >= 0; i--)
            {
                ct.ThrowIfCancellationRequested();
                bool full = true;
                Array.Copy(initMask, trial, words);
                for (int j = 0; j < chosen.Count; j++)
                {
                    if (j == i) continue;
                    int b = chosen[j] * words;
                    for (int w = 0; w < words; w++) trial[w] |= masks[b + w];
                }
                for (int w = 0; w < words; w++)
                {
                    // 末块要忽略超出 samples.Length 的假位（掩码从不置假位，这里只做防御性清义）
                    ulong want = (w == words - 1 && tail != 0) ? (1UL << tail) - 1UL : 0xFFFFFFFFFFFFFFFFUL;
                    if ((trial[w] & want) != want) { full = false; break; }
                }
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
            foreach (var dir in initialDirs)
                foreach (int j in fineBucket.Query(dir, alphaDeg)) fineCov[j] = true;
            foreach (int c in chosen)
                foreach (int j in fineBucket.Query(candidates[c], alphaDeg)) fineCov[j] = true;

            var fineCand = new SphereBucketIndex(candidates, 8);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                // 收集所有未覆盖点（全局扫描——原实现只查第一个洞，洞在禁点区时直接放弃，
                // 后续洞也不补了（用户实测 99.9951%））
                var holes = new List<int>();
                for (int j = 0; j < fineCov.Length; j++)
                    if (!fineCov[j]) holes.Add(j);
                if (holes.Count == 0) break;
                int best = -1, bestGain = 0;
                int hIter = 0;
                foreach (int hole in holes)
                {
                    if ((hIter++ & 63) == 0) ct.ThrowIfCancellationRequested();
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
            int b = c * words;
            for (int w = 0; w < words; w++) nCov[w] |= masks[b + w];
        }
        for (int w = 0; w < words; w++) covered += PopCount(nCov[w]);
        result.Coverage = (double)covered / samples.Length;
        return result;
    }

    /// <summary>独立验证：用不同规模的 Fibonacci 采样复验覆盖率。</summary>
    public static double Verify(SVec3[] chosenDirs, double alphaDeg, int nIndep, CancellationToken ct = default)
    {
        var indep = SphereMath.FibSphere(nIndep);
        var bucket = new SphereBucketIndex(indep, 3);
        var covered = new bool[indep.Length];
        foreach (var c in chosenDirs)
        {
            ct.ThrowIfCancellationRequested();
            foreach (int j in bucket.Query(c, alphaDeg)) covered[j] = true;
        }
        int n = 0;
        for (int j = 0; j < covered.Length; j++) if (covered[j]) n++;
        return (double)n / indep.Length;
    }

    /// <summary>构建经纬网格候选点，剔除禁点膨胀区。
    /// 建筑等禁点按 inflateDeg 剔除；矿脉按 veinInflateDeg 独立剔除（两套膨胀互不影响）。</summary>
    public static SVec3[] BuildCandidates(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, CancellationToken ct = default)
        => BuildCandidates(gridDeg, blocked, inflateDeg, veinBlocked, veinInflateDeg, null, ct);

    /// <summary>构建经纬网格候选点，剔除禁点膨胀区及额外变半径禁区（如黑雾核心/引怪圈）。</summary>
    public static SVec3[] BuildCandidates(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, BlockedZone[]? extraZones, CancellationToken ct = default)
    {
        var list = new List<SVec3>();
        // 禁点分桶：O(候选×禁点) → O(候选)，传送带密集星球（几十万禁点）不卡。
        // 命中判定走 AnyHit / AnyZoneHit（零分配 + 命中即退出）。
        SphereBucketIndex? bIdx = blocked.Length > 0 ? new SphereBucketIndex(blocked, 16) : null;
        SphereBucketIndex? vIdx = veinBlocked.Length > 0 ? new SphereBucketIndex(veinBlocked, 16) : null;

        // 变半径禁区拆分：中小半径（玩家建筑/预建造/装饰植被/黑雾建筑碰撞体）走分桶 O(1) 提前退出；
        // 大半径（黑雾基地核心/引怪圈/炮塔射程）数量极少，保留线性判定。
        const double SmallZoneMaxDeg = 12.0;
        SVec3[]? smallDirs = null;
        float[]? smallChordSq = null;
        double maxSmallDeg = 0.0;
        var largeDirs = new List<SVec3>();
        var largeCos = new List<double>();
        if (extraZones != null && extraZones.Length > 0)
        {
            var sd = new List<SVec3>(extraZones.Length);
            var sc = new List<float>(extraZones.Length);
            for (int k = 0; k < extraZones.Length; k++)
            {
                double r = Math.Min(180.0, Math.Max(0.0, extraZones[k].RadiusDeg));
                if (r <= 0.0) continue;
                if (r <= SmallZoneMaxDeg)
                {
                    sd.Add(extraZones[k].Dir);
                    double chord = SphereMath.ChordOf(r);
                    sc.Add((float)(chord * chord));
                    if (r > maxSmallDeg) maxSmallDeg = r;
                }
                else
                {
                    largeDirs.Add(extraZones[k].Dir);
                    largeCos.Add(Math.Cos(r * Math.PI / 180.0));
                }
            }
            if (sd.Count > 0)
            {
                smallDirs = sd.ToArray();
                smallChordSq = sc.ToArray();
            }
        }
        SphereBucketIndex? smallIdx = smallDirs != null ? new SphereBucketIndex(smallDirs, 16) : null;

        for (double lat = -90; lat <= 90 + 1e-9; lat += gridDeg)
        {
            ct.ThrowIfCancellationRequested();
            for (double lon = 0; lon < 360 - 1e-9; lon += gridDeg)
            {
                var v = SphereMath.LatLon(lat, lon);
                if (bIdx != null && bIdx.AnyHit(v, inflateDeg)) continue;
                if (vIdx != null && vIdx.AnyHit(v, veinInflateDeg)) continue;
                if (smallIdx != null && smallIdx.AnyZoneHit(v, maxSmallDeg, smallChordSq!)) continue;
                bool hitLarge = false;
                for (int k = 0; k < largeDirs.Count; k++)
                {
                    if (SVec3.Dot(v, largeDirs[k]) >= largeCos[k]) { hitLarge = true; break; }
                }
                if (hitLarge) continue;
                list.Add(v);
            }
        }
        return list.ToArray();
    }
}
