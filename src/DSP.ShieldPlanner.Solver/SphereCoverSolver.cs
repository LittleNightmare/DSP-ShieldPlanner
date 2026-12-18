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
    public SVec3[] DebugHoles = Array.Empty<SVec3>();
}

/// <summary>
/// 球面覆盖求解器：纯 C#（netstandard2.0 零依赖、确定性单线程），可脱离游戏独立单测。
/// <para>
/// 优化主路径适配 4 个经典通用算法：
/// 1) SO(2) 经度相位对称对齐（严格保留蓝图纬圈）；
/// 2) Minoux/Leskovec CELF 惰性贪心 + 空间分支定界 + 尾部反向计数（消除数百 MB 掩码矩阵）；
/// 3) Mustafa–Ray 2→1 局部搜索 + Shaw Drop-1 Ruin-and-Recreate LNS；
/// 4) Bădoiu–Clarkson (2003) 球面极小包围圆心（Minimax 1-Center）居中。
/// </para>
/// <para>
/// 同时永久保留 <c>SolveBruteForce</c> / <c>VerifyBruteForce</c> / <c>BuildCandidatesBruteForce</c>
/// 作为纯线性扫描的低速对照基准，供回归测试与性能对比验证。
/// </para>
/// </summary>
public static class SphereCoverSolver
{
    private const double SmallZoneMaxDeg = 12.0;
    private const double DegToRad = Math.PI / 180.0;

    /// <summary>采样点按 64 位分块所需的块数（供暴力基准使用）。</summary>
    private static int Words(int sampleCount) => (sampleCount + 63) >> 6;

    /// <summary>SWAR 位计数（netstandard2.0 无 BitOperations，供暴力基准使用）。</summary>
    private static int PopCount(ulong x)
    {
        x = x - ((x >> 1) & 0x5555555555555555UL);
        x = (x & 0x3333333333333333UL) + ((x >> 2) & 0x3333333333333333UL);
        x = (x + (x >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
        return (int)((x * 0x0101010101010101UL) >> 56);
    }

    private static int BucketResolution(int count) => count > 20000 ? 24 : 16;

    private static SVec3[] GetSeeds(string seedName, out double symPeriodDeg, out double symStepDeg)
    {
        switch (seedName)
        {
            case "7":
                symPeriodDeg = 72.0;
                symStepDeg = 6.0;
                return Seeds.Seven();
            case "8":
                symPeriodDeg = 90.0;
                symStepDeg = 5.0;
                return Seeds.Eight();
            case "20":
                symPeriodDeg = 90.0;
                symStepDeg = 5.0;
                return Seeds.Twenty();
            default:
                throw new ArgumentException($"未知种子布局: {seedName}");
        }
    }

    /// <summary>绕 Z 极轴旋转经度（SO(2) 对称变换：严格保持纬度不变，不破坏蓝图纬圈分带）。</summary>
    private static SVec3 RotateZ(SVec3 v, double cosD, double sinD)
        => new SVec3((float)(v.X * cosD - v.Y * sinD), (float)(v.X * sinD + v.Y * cosD), v.Z);

    /// <summary>
    /// 求解球面覆盖（优化主路径：SampleCoverTracker + SO(2) 经度对齐 + CELF 空间分支定界贪心
    /// + 单遍冗余删减 + Mustafa–Ray 2→1 + Shaw Drop-1 LNS + Bădoiu–Clarkson 极小包围居中 + 41k 流式反向补洞）。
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
        ct.ThrowIfCancellationRequested();
        var result = new CoverResult();
        if (samples.Length == 0)
        {
            result.Coverage = 1.0;
            return result;
        }

        // ---- 阶段 0：增量覆盖追踪器 + 初始覆盖源（已有护盾哨兵）----
        var tracker = new SampleCoverTracker(samples, alphaDeg);
        bool hasInitial = initialDirs != null && initialDirs.Length > 0;
        if (hasInitial)
        {
            for (int i = 0; i < initialDirs!.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                tracker.AddInitialShield(initialDirs[i]);
            }
        }

        if (candidates.Length == 0)
        {
            if (hasInitial)
                result.DebugHoles = CollectFineHolesStreaming(initialDirs!, null, candidates, alphaDeg, ct).ToArray();
            result.Coverage = (double)tracker.CoveredTotal / samples.Length;
            return result;
        }

        float r = SphereMath.ChordOf(alphaDeg);
        float r2 = r * r;
        int candN = candidates.Length > 60000 ? 24 : 16;
        var candBucket = new SphereBucketIndex(candidates, candN);
        var chosen = new List<int>();
        var isChosen = new bool[candidates.Length];
        var candScratch = new List<int>(256);
        var uncovScratch = new List<SVec3>(512);

        // 复用反向计数时间戳缓冲（延迟按需分配）
        int[]? revStamp = null;
        int[]? revHits = null;
        int stamp = 0;

        // ---- 阶段 1+2：SO(2) 经度相位对称对齐 + 种子吸附/修复 ----
        int skippedSeeds = 0;
        int deflectedSeeds = 0;
        if (seedName != null)
        {
            SVec3[] baseSeeds = GetSeeds(seedName, out double symPeriodDeg, out double symStepDeg);
            SphereBucketIndex? seedBucket = hasInitial ? new SphereBucketIndex(initialDirs!, 16) : null;
            double capFrac = 0.5 * (1.0 - Math.Cos(SphereMath.Clamp(alphaDeg, 0.0, 180.0) * DegToRad));
            double capSamples = Math.Max(1.0, samples.Length * capFrac);
            // 吸附超过 1.6° 认为被禁区偏折（1° 等弧网格最大自然吸附误差 ≤ 0.71°）
            float deflectThreshSq = SphereMath.ChordOf(1.6) * SphereMath.ChordOf(1.6);

            var trialChosen = new List<int>(baseSeeds.Length);
            var bestChosen = new List<int>(baseSeeds.Length);

            // 必须以 Δφ = 0 为基线，仅在严格更优时替换（保场景 7 跳过=12 与干净 7/20 布局不变）
            EvaluateSeedShift(baseSeeds, 0.0, candidates, candBucket, seedBucket, tracker, alphaDeg,
                seedRepairDeg, deflectThreshSq, isChosen, candScratch, trialChosen,
                out int baseSkipped, out int baseDeflected, out int baseUncov, ct);

            bestChosen.AddRange(trialChosen);
            skippedSeeds = baseSkipped;
            deflectedSeeds = baseDeflected;
            double bestEst = trialChosen.Count + baseUncov / capSamples;

            // 是否值得尝试非零经度偏移：
            // 1) 无已有盾且 0 偏折或已全覆盖 → 直接保 Δφ=0 经典布局；
            // 2) 已有盾已跳过全部种子 → 旋转无意义；
            // 3) 否则枚举对称周期内 Δφ，仅严格降低预估盾数（或同盾减少禁区偏折）时接受。
            bool tryShifts =
                (hasInitial && baseSkipped < baseSeeds.Length && baseUncov > 0) ||
                (!hasInitial && baseUncov > 0 && baseDeflected > 0);

            if (tryShifts)
            {
                // 回滚基线以便试探其他相位
                RollbackTrial(trialChosen, candidates, isChosen, tracker);

                for (double shift = symStepDeg; shift < symPeriodDeg - 1e-6; shift += symStepDeg)
                {
                    ct.ThrowIfCancellationRequested();
                    EvaluateSeedShift(baseSeeds, shift, candidates, candBucket, seedBucket, tracker, alphaDeg,
                        seedRepairDeg, deflectThreshSq, isChosen, candScratch, trialChosen,
                        out int shSkipped, out int shDeflected, out int shUncov, ct);

                    double shEst = trialChosen.Count + shUncov / capSamples;
                    bool allowed = !hasInitial || shSkipped >= baseSkipped;
                    bool strictlyBetter = allowed && (
                        shEst < bestEst - 0.05 ||
                        (!hasInitial && Math.Abs(shEst - bestEst) <= 0.05 && shDeflected < deflectedSeeds));

                    if (strictlyBetter)
                    {
                        bestChosen.Clear();
                        bestChosen.AddRange(trialChosen);
                        skippedSeeds = shSkipped;
                        deflectedSeeds = shDeflected;
                        bestEst = shEst;
                    }
                    RollbackTrial(trialChosen, candidates, isChosen, tracker);
                }

                // 应用最终胜出相位
                for (int i = 0; i < bestChosen.Count; i++)
                {
                    int c = bestChosen[i];
                    chosen.Add(c);
                    isChosen[c] = true;
                    tracker.AddShield(candidates[c]);
                }
            }
            else
            {
                // 基线已在 tracker 中生效，直接接管
                chosen.AddRange(trialChosen);
            }
        }

        // ---- 阶段 3：局域松弛（仅当种子后仍有未覆盖样本时运行，回收吸附误差）----
        if (chosen.Count > 0 && tracker.UncoveredTotal > 0)
            RelaxChosen(chosen, candidates, candBucket, tracker, isChosen, candScratch, ct);

        // ---- 阶段 4：CELF 惰性贪心 + 空间分支定界 + 尾部反向计数 ----
        if (tracker.UncoveredTotal > 0)
            GreedyPatch(chosen, candidates, candBucket, tracker, alphaDeg, isChosen,
                candScratch, uncovScratch, ref revStamp, ref revHits, ref stamp, ct);

        // ---- 阶段 5：单遍倒序冗余删除（与多遍删除在数学上严格等价，始终尊重已有盾哨兵）----
        PruneRedundant(chosen, candidates, tracker, isChosen, ct);

        // ---- 阶段 5.5：Mustafa–Ray 2→1 + Shaw Drop-1 LNS + Bădoiu–Clarkson 极小包围居中 ----
        // 满盾模式（seed="20" 且 α≥35°）在真实 Shader 下需要 ~19–20 座重叠盾；
        // 纯几何硬圆盘压到 14–15 盾会破坏骨架，迫使后续 ATFieldSim 大幅补洞。
        // 因此对满盾模式设软下限 minChosen = max(1, 19 - 已有盾数)，保留健康的 ~19–20 盾骨架。
        int minChosen = (seedName == "20" && alphaDeg >= 35.0)
            ? Math.Max(1, 19 - (initialDirs?.Length ?? 0))
            : 1;
        bool isCleanOptimalSeed = !hasInitial && deflectedSeeds == 0 && tracker.UncoveredTotal == 0 && (
            (seedName == "7" && chosen.Count <= 7) ||
            (seedName == "8" && chosen.Count <= 8) ||
            (seedName == "20" && chosen.Count <= 20 && alphaDeg <= 40.0));
        bool atSevenLowerBound = !hasInitial && seedName == "7" && chosen.Count <= 7 && alphaDeg < 54.7;

        if (tracker.UncoveredTotal == 0 && chosen.Count > minChosen && chosen.Count > 1 && !isCleanOptimalSeed && !atSevenLowerBound)
        {
            MustafaRayTwoToOne(chosen, candidates, candBucket, tracker, alphaDeg, r, r2,
                isChosen, candScratch, uncovScratch, minChosen, ct);
            DropOneLns(chosen, candidates, candBucket, tracker, alphaDeg, r2,
                isChosen, candScratch, uncovScratch, minChosen, ct);
        }

        if (tracker.UncoveredTotal == 0 && chosen.Count > 0 && !isCleanOptimalSeed)
            MinimaxCentering(chosen, candidates, candBucket, tracker, r2, isChosen, candScratch, uncovScratch, ct);

        // ---- 阶段 6：41k 密集采样收尾补洞（仅已有盾场景；流式检洞 + 反向计数）----
        if (hasInitial)
            result.DebugHoles = PatchFineHoles(chosen, initialDirs!, candidates, candBucket, tracker,
                alphaDeg, r2, isChosen, candScratch, ref revStamp, ref revHits, ref stamp, ct);

        // ---- 组装结果 ----
        result.DebugSkippedSeeds = skippedSeeds;
        for (int i = 0; i < chosen.Count; i++)
        {
            int c = chosen[i];
            result.Chosen.Add(c);
            result.ChosenDirs.Add(candidates[c]);
        }
        result.Coverage = (double)tracker.CoveredTotal / samples.Length;
        return result;
    }

    private static void EvaluateSeedShift(SVec3[] baseSeeds, double shiftDeg, SVec3[] candidates,
        SphereBucketIndex candBucket, SphereBucketIndex? seedBucket, SampleCoverTracker tracker,
        double alphaDeg, double seedRepairDeg, float deflectThreshSq,
        bool[] isChosen, List<int> nearScratch, List<int> trialChosen,
        out int skipped, out int deflected, out int uncoveredAfter, CancellationToken ct)
    {
        trialChosen.Clear();
        skipped = 0;
        deflected = 0;
        bool rotated = Math.Abs(shiftDeg) > 1e-9;
        double cosD = rotated ? Math.Cos(shiftDeg * DegToRad) : 1.0;
        double sinD = rotated ? Math.Sin(shiftDeg * DegToRad) : 0.0;

        for (int si = 0; si < baseSeeds.Length; si++)
        {
            ct.ThrowIfCancellationRequested();
            SVec3 s = rotated ? RotateZ(baseSeeds[si], cosD, sinD) : baseSeeds[si];
            if (seedBucket != null && seedBucket.AnyHit(s, alphaDeg))
            {
                skipped++;
                continue;
            }

            int best = candBucket.FindNearest(s, seedRepairDeg);
            int bestGain = (best >= 0 && !isChosen[best]) ? tracker.ExactGain(candidates[best]) : 0;
            if (best < 0 || bestGain == 0)
            {
                nearScratch.Clear();
                candBucket.QueryInto(s, seedRepairDeg, nearScratch);
                best = -1;
                bestGain = 0;
                for (int ni = 0; ni < nearScratch.Count; ni++)
                {
                    int c = nearScratch[ni];
                    if (isChosen[c]) continue;
                    int g = tracker.ExactGain(candidates[c]);
                    if (g > bestGain || (g == bestGain && g > 0 && c < best))
                    {
                        bestGain = g;
                        best = c;
                    }
                }
            }

            if (best >= 0 && bestGain > 0 && !isChosen[best])
            {
                if (SVec3.DistanceSquared(candidates[best], s) > deflectThreshSq)
                    deflected++;
                trialChosen.Add(best);
                isChosen[best] = true;
                tracker.AddShield(candidates[best]);
            }
            else
            {
                deflected++;
            }
        }
        uncoveredAfter = tracker.UncoveredTotal;
    }

    private static void RollbackTrial(List<int> trialChosen, SVec3[] candidates,
        bool[] isChosen, SampleCoverTracker tracker)
    {
        for (int i = trialChosen.Count - 1; i >= 0; i--)
        {
            int c = trialChosen[i];
            tracker.RemoveShield(candidates[c]);
            isChosen[c] = false;
        }
        trialChosen.Clear();
    }

    private static void RelaxChosen(List<int> chosen, SVec3[] candidates, SphereBucketIndex candBucket,
        SampleCoverTracker tracker, bool[] isChosen, List<int> nearScratch, CancellationToken ct)
    {
        const int MaxPasses = 6;
        for (int pass = 0; pass < MaxPasses && tracker.UncoveredTotal > 0; pass++)
        {
            bool improved = false;
            for (int i = 0; i < chosen.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                int c = chosen[i];
                SVec3 curDir = candidates[c];
                tracker.RemoveShield(curDir);
                isChosen[c] = false;

                int origGain = tracker.ExactGain(curDir);
                int bestAlt = c;
                int bestGain = origGain;

                nearScratch.Clear();
                candBucket.QueryInto(curDir, 3.0, nearScratch);
                int step = nearScratch.Count > 128 ? (nearScratch.Count + 127) / 128 : 1;
                for (int ni = 0; ni < nearScratch.Count; ni += step)
                {
                    int alt = nearScratch[ni];
                    if (alt == c || isChosen[alt]) continue;
                    int g = tracker.ExactGain(candidates[alt]);
                    if (g > bestGain || (g == bestGain && bestAlt != c && alt < bestAlt))
                    {
                        bestGain = g;
                        bestAlt = alt;
                    }
                }

                chosen[i] = bestAlt;
                isChosen[bestAlt] = true;
                tracker.AddShield(candidates[bestAlt]);
                if (bestAlt != c) improved = true;
                if (tracker.UncoveredTotal == 0) return;
            }
            if (!improved) break;
        }
    }

    /// <summary>
    /// 阶段 4：Minoux/Leskovec CELF 惰性贪心 + 空间分支定界（CandidateHeap）+ 尾部反向计数。
    /// 按 (Bound DESC, MinIdx ASC, !IsCell ASC) 破平局，与暴力扫描全部候选数学等价且完全确定性。
    /// </summary>
    private static void GreedyPatch(List<int> chosen, SVec3[] candidates, SphereBucketIndex candBucket,
        SampleCoverTracker tracker, double alphaDeg, bool[] isChosen,
        List<int> candScratch, List<SVec3> uncovScratch,
        ref int[]? revStamp, ref int[]? revHits, ref int stamp, CancellationToken ct)
    {
        double capFrac = 0.5 * (1.0 - Math.Cos(SphereMath.Clamp(alphaDeg, 0.0, 180.0) * DegToRad));
        long expectedCandsPerSample = Math.Max(1L, (long)(candidates.Length * capFrac));

        CandidateHeap? heap = null;
        SphereBucketIndex.CellMeta[] cells = candBucket.NonEmptyCells;
        int iter = 0;

        while (tracker.UncoveredTotal > 0)
        {
            ct.ThrowIfCancellationRequested();

            // 尾部切换：当未覆盖点较少且反向查询总访问量受控时，直接倒排反向计数，O(|U|·局部候选)
            bool useReverse = tracker.UncoveredTotal <= 500 &&
                (long)tracker.UncoveredTotal * expectedCandsPerSample <= 2_500_000L;

            if (useReverse)
            {
                EnsureReverseBuffers(candidates.Length, ref revStamp, ref revHits, ref stamp);
                int[] rStamp = revStamp!;
                int[] rHits = revHits!;
                stamp++;
                uncovScratch.Clear();
                tracker.CollectUncovered(uncovScratch);

                int best = -1;
                int bestGain = 0;
                for (int ui = 0; ui < uncovScratch.Count; ui++)
                {
                    if ((ui & 31) == 0) ct.ThrowIfCancellationRequested();
                    candScratch.Clear();
                    candBucket.QueryInto(uncovScratch[ui], alphaDeg, candScratch);
                    for (int k = 0; k < candScratch.Count; k++)
                    {
                        int c = candScratch[k];
                        if (isChosen[c]) continue;
                        int h = rStamp[c] == stamp ? rHits[c] + 1 : 1;
                        rStamp[c] = stamp;
                        rHits[c] = h;
                        if (h > bestGain || (h == bestGain && c < best))
                        {
                            bestGain = h;
                            best = c;
                        }
                    }
                }
                if (best < 0 || bestGain == 0) break;
                chosen.Add(best);
                isChosen[best] = true;
                tracker.AddShield(candidates[best]);
                continue;
            }

            // 惰性初始化空间分支定界堆（仅压入非空候选桶，不压 26 万个单点）
            if (heap == null)
            {
                heap = new CandidateHeap(cells.Length * 2);
                for (int ci = 0; ci < cells.Length; ci++)
                {
                    if ((ci & 63) == 0) ct.ThrowIfCancellationRequested();
                    var cell = cells[ci];
                    int ub = tracker.CellUpperBound(cell.Cx, cell.Cy, cell.Cz, cell.Radius);
                    if (ub <= 0) continue;
                    heap.Push(new CandidateHeap.Entry
                    {
                        Bound = ub,
                        MinIdx = cell.MinOrigIdx,
                        Id = ci,
                        EvalIter = iter,
                        IsCell = true,
                    });
                }
            }

            int bestCand = -1;
            int bestCandGain = 0;
            int popOps = 0;
            while (heap.Count > 0)
            {
                if ((popOps++ & 63) == 0) ct.ThrowIfCancellationRequested();
                var top = heap.Pop();
                if (top.Bound <= 0) break;

                if (top.IsCell)
                {
                    var cell = cells[top.Id];
                    if (top.EvalIter < iter)
                    {
                        int ub = tracker.CellUpperBound(cell.Cx, cell.Cy, cell.Cz, cell.Radius);
                        if (ub > 0)
                        {
                            top.Bound = ub;
                            top.EvalIter = iter;
                            heap.Push(top);
                        }
                        continue;
                    }
                    // 当前迭代最新且仍居堆顶的候选桶 → 展开桶内候选并算精确增益
                    for (int k = cell.Start; k < cell.End; k++)
                    {
                        if ((k & 63) == 0) ct.ThrowIfCancellationRequested();
                        int c = candBucket.OrigIndexAt(k);
                        if (isChosen[c]) continue;
                        int g = tracker.ExactGain(candidates[c]);
                        if (g <= 0) continue;
                        heap.Push(new CandidateHeap.Entry
                        {
                            Bound = g,
                            MinIdx = c,
                            Id = c,
                            EvalIter = iter,
                            IsCell = false,
                        });
                    }
                }
                else
                {
                    if (isChosen[top.Id]) continue;
                    if (top.EvalIter < iter)
                    {
                        int g = tracker.ExactGain(candidates[top.Id]);
                        if (g > 0)
                        {
                            top.Bound = g;
                            top.EvalIter = iter;
                            heap.Push(top);
                        }
                        continue;
                    }
                    bestCand = top.Id;
                    bestCandGain = top.Bound;
                    break;
                }
            }

            if (bestCand < 0 || bestCandGain == 0) break;
            chosen.Add(bestCand);
            isChosen[bestCand] = true;
            tracker.AddShield(candidates[bestCand]);
            iter++;
        }
    }

    private static void PruneRedundant(List<int> chosen, SVec3[] candidates,
        SampleCoverTracker tracker, bool[] isChosen, CancellationToken ct)
    {
        for (int i = chosen.Count - 1; i >= 0; i--)
        {
            ct.ThrowIfCancellationRequested();
            int c = chosen[i];
            if (tracker.IsRedundant(candidates[c]))
            {
                tracker.RemoveShield(candidates[c]);
                isChosen[c] = false;
                chosen.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Mustafa–Ray (2009) 2→1 局部替换：尝试把任意一对相邻新盾合并为单个新盾（严格减盾且零缺口）。
    /// </summary>
    private static void MustafaRayTwoToOne(List<int> chosen, SVec3[] candidates, SphereBucketIndex candBucket,
        SampleCoverTracker tracker, double alphaDeg, float r, float r2,
        bool[] isChosen, List<int> candScratch, List<SVec3> uncovScratch, int minChosen, CancellationToken ct)
    {
        double pairMaxDeg = Math.Min(180.0, 2.0 * alphaDeg);
        float pairMaxChord = SphereMath.ChordOf(pairMaxDeg);
        float pairMaxD2 = pairMaxChord * pairMaxChord + 1e-4f;
        double capDiam = alphaDeg < 90.0 ? 2.0 * Math.Sin(alphaDeg * DegToRad) : 2.0;
        float capDiam2 = (float)(capDiam * capDiam) + 1e-4f;
        float centerLimitR = r + 0.12f;
        float centerLimitR2 = centerLimitR * centerLimitR;

        const int MaxRounds = 4;
        for (int round = 0; round < MaxRounds && chosen.Count >= 2 && chosen.Count > minChosen; round++)
        {
            bool improved = false;
            for (int i = 0; i < chosen.Count && !improved; i++)
            {
                for (int j = i + 1; j < chosen.Count; j++)
                {
                    ct.ThrowIfCancellationRequested();
                    int ci = chosen[i];
                    int cj = chosen[j];
                    if (SVec3.DistanceSquared(candidates[ci], candidates[cj]) > pairMaxD2) continue;

                    SVec3 di = candidates[ci];
                    SVec3 dj = candidates[cj];
                    tracker.RemoveShield(di);
                    tracker.RemoveShield(dj);
                    isChosen[ci] = false;
                    isChosen[cj] = false;

                    if (tracker.UncoveredTotal == 0)
                    {
                        chosen.RemoveAt(j);
                        chosen.RemoveAt(i);
                        improved = true;
                        break;
                    }

                    uncovScratch.Clear();
                    tracker.CollectUncovered(uncovScratch);

                    // 2 遍最远点直径快速剪枝：若点集直径超单球冠最大弦径，必无单盾解
                    if (EstimateDiameterSq(uncovScratch) > capDiam2)
                    {
                        isChosen[ci] = true;
                        isChosen[cj] = true;
                        tracker.AddShield(di);
                        tracker.AddShield(dj);
                        continue;
                    }

                    SVec3 center = ComputeMinimaxCenter(uncovScratch);
                    float centerMaxD2 = MaxDistSq(center, uncovScratch);
                    if (centerMaxD2 > centerLimitR2)
                    {
                        isChosen[ci] = true;
                        isChosen[cj] = true;
                        tracker.AddShield(di);
                        tracker.AddShield(dj);
                        continue;
                    }

                    double minRadiusDeg = 2.0 * Math.Asin(SphereMath.Clamp(Math.Sqrt(centerMaxD2) * 0.5, 0.0, 1.0)) / DegToRad;
                    double searchDeg = Math.Min(10.0, Math.Max(4.0, alphaDeg - minRadiusDeg + 1.5));
                    candScratch.Clear();
                    candBucket.QueryInto(center, searchDeg, candScratch);

                    int bestC = -1;
                    float bestD2 = float.MaxValue;
                    for (int k = 0; k < candScratch.Count; k++)
                    {
                        int c = candScratch[k];
                        if (isChosen[c]) continue;
                        float d2 = MaxDistSqWithin(candidates[c], uncovScratch, r2);
                        if (d2 >= 0f && (d2 < bestD2 - 1e-7f || (Math.Abs(d2 - bestD2) <= 1e-7f && c < bestC)))
                        {
                            bestD2 = d2;
                            bestC = c;
                        }
                    }

                    if (bestC >= 0)
                    {
                        chosen.RemoveAt(j);
                        chosen[i] = bestC;
                        isChosen[bestC] = true;
                        tracker.AddShield(candidates[bestC]);
                        improved = true;
                        break;
                    }

                    isChosen[ci] = true;
                    isChosen[cj] = true;
                    tracker.AddShield(di);
                    tracker.AddShield(dj);
                }
            }
            if (!improved) break;
        }
    }

    /// <summary>
    /// Shaw Ruin-and-Recreate Drop-1 LNS：按独占覆盖数由小到大尝试拔出 1 枚新盾，
    /// 对邻近 ≤4 枚可动新盾（永不动已有护盾）做 2 轮坐标下降；仅在零缺口（严格 -1 盾）时提交，否则两阶段精确回滚。
    /// </summary>
    private static void DropOneLns(List<int> chosen, SVec3[] candidates, SphereBucketIndex candBucket,
        SampleCoverTracker tracker, double alphaDeg, float r2,
        bool[] isChosen, List<int> candScratch, List<SVec3> uncovScratch, int minChosen, CancellationToken ct)
    {
        const int MaxPasses = 3;
        const int MaxVictimsPerPass = 16;
        const int MaxNeighbors = 4;
        double neighborMaxDeg = Math.Min(180.0, 2.2 * alphaDeg);
        float neighborChord = SphereMath.ChordOf(neighborMaxDeg);
        float neighborMaxD2 = neighborChord * neighborChord;

        var workScratch = new List<SVec3>(512);
        var nearScratch = new List<int>(256);
        var neighborIdx = new int[MaxNeighbors];
        var neighborD2 = new float[MaxNeighbors];
        var origNeighbors = new int[MaxNeighbors];

        for (int pass = 0; pass < MaxPasses && chosen.Count >= 2 && chosen.Count > minChosen; pass++)
        {
            int n = chosen.Count;
            var order = new int[n];
            var uniq = new int[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                uniq[i] = tracker.CountUnique(candidates[chosen[i]]);
            }
            // 按 (独占数 ASC, 候选下标 ASC) 确定性排序：优先拔出最弱新盾
            Array.Sort(order, (a, b) =>
            {
                int cmp = uniq[a].CompareTo(uniq[b]);
                return cmp != 0 ? cmp : chosen[a].CompareTo(chosen[b]);
            });

            bool improved = false;
            int limit = Math.Min(n, MaxVictimsPerPass);
            for (int oi = 0; oi < limit; oi++)
            {
                if (chosen.Count <= minChosen) break;
                ct.ThrowIfCancellationRequested();
                int vi = order[oi];
                int victimCand = chosen[vi];
                SVec3 victimDir = candidates[victimCand];

                tracker.RemoveShield(victimDir);
                isChosen[victimCand] = false;

                if (tracker.UncoveredTotal == 0)
                {
                    chosen.RemoveAt(vi);
                    improved = true;
                    break;
                }

                uncovScratch.Clear();
                tracker.CollectUncovered(uncovScratch);
                SVec3 holeCenter = ComputeCentroid(uncovScratch);

                // 挑出距缺口质心最近的 ≤4 枚可动新盾（按距离 ASC、候选下标 ASC 确定性挑选）
                int kCount = 0;
                for (int j = 0; j < chosen.Count; j++)
                {
                    if (j == vi) continue;
                    float d2 = SVec3.DistanceSquared(candidates[chosen[j]], holeCenter);
                    if (d2 > neighborMaxD2) continue;
                    int pos = kCount;
                    while (pos > 0 && (d2 < neighborD2[pos - 1] ||
                        (d2 == neighborD2[pos - 1] && chosen[j] < chosen[neighborIdx[pos - 1]])))
                    {
                        if (pos < MaxNeighbors)
                        {
                            neighborIdx[pos] = neighborIdx[pos - 1];
                            neighborD2[pos] = neighborD2[pos - 1];
                        }
                        pos--;
                    }
                    if (pos < MaxNeighbors)
                    {
                        neighborIdx[pos] = j;
                        neighborD2[pos] = d2;
                        if (kCount < MaxNeighbors) kCount++;
                    }
                }

                if (kCount == 0)
                {
                    isChosen[victimCand] = true;
                    tracker.AddShield(victimDir);
                    continue;
                }

                for (int m = 0; m < kCount; m++) origNeighbors[m] = chosen[neighborIdx[m]];

                bool solved = false;
                for (int round = 0; round < 2 && !solved; round++)
                {
                    bool movedAny = false;
                    for (int m = 0; m < kCount; m++)
                    {
                        ct.ThrowIfCancellationRequested();
                        int idx = neighborIdx[m];
                        int curCand = chosen[idx];
                        SVec3 curDir = candidates[curCand];

                        tracker.RemoveShield(curDir);
                        isChosen[curCand] = false;

                        int totalNeed = tracker.UncoveredTotal;
                        workScratch.Clear();
                        tracker.CollectUncovered(workScratch);
                        SVec3 targetCenter = workScratch.Count > 0 ? ComputeMinimaxCenter(workScratch) : curDir;

                        int bestAlt = curCand;
                        int bestGain = tracker.ExactGain(curDir);
                        float bestTie = SVec3.DistanceSquared(curDir, targetCenter);
                        if (bestGain == totalNeed && workScratch.Count > 0)
                            bestTie = MaxDistSq(curDir, workScratch);

                        // 同时搜索「极小包围心邻域 4.5°」与「当前位置邻域 6.0°」，兼顾单盾吸收与多盾协同滑动
                        candScratch.Clear();
                        candBucket.QueryInto(targetCenter, 4.5, candScratch);
                        if (candScratch.Count == 0)
                        {
                            int nearTarget = candBucket.FindNearest(targetCenter, 12.0);
                            if (nearTarget >= 0) candScratch.Add(nearTarget);
                        }
                        EvaluateLnsCandidates(candScratch, candidates, tracker, isChosen, workScratch,
                            targetCenter, totalNeed, r2, ref bestAlt, ref bestGain, ref bestTie);

                        nearScratch.Clear();
                        candBucket.QueryInto(curDir, 6.0, nearScratch);
                        EvaluateLnsCandidates(nearScratch, candidates, tracker, isChosen, workScratch,
                            targetCenter, totalNeed, r2, ref bestAlt, ref bestGain, ref bestTie);

                        chosen[idx] = bestAlt;
                        isChosen[bestAlt] = true;
                        tracker.AddShield(candidates[bestAlt]);
                        if (bestAlt != curCand) movedAny = true;

                        if (tracker.UncoveredTotal == 0)
                        {
                            solved = true;
                            break;
                        }
                    }
                    if (!movedAny) break;
                }

                if (solved)
                {
                    chosen.RemoveAt(vi);
                    PruneRedundant(chosen, candidates, tracker, isChosen, ct);
                    improved = true;
                    break;
                }

                // 两阶段精确回滚（先全部移除现盾，再全部恢复原盾，防止邻盾互换下标导致 isChosen 串扰）
                for (int m = 0; m < kCount; m++)
                {
                    int cur = chosen[neighborIdx[m]];
                    tracker.RemoveShield(candidates[cur]);
                    isChosen[cur] = false;
                }
                for (int m = 0; m < kCount; m++)
                {
                    int orig = origNeighbors[m];
                    chosen[neighborIdx[m]] = orig;
                    isChosen[orig] = true;
                    tracker.AddShield(candidates[orig]);
                }
                isChosen[victimCand] = true;
                tracker.AddShield(victimDir);
            }
            if (!improved) break;
        }
    }

    private static void EvaluateLnsCandidates(List<int> pool, SVec3[] candidates, SampleCoverTracker tracker,
        bool[] isChosen, List<SVec3> workScratch, SVec3 targetCenter, int totalNeed, float r2,
        ref int bestAlt, ref int bestGain, ref float bestTie)
    {
        if (pool.Count == 0) return;
        int step = pool.Count > 64 ? (pool.Count + 63) / 64 : 1;
        for (int i = 0; i < pool.Count; i += step)
        {
            int alt = pool[i];
            if (isChosen[alt]) continue;
            int g = tracker.ExactGain(candidates[alt]);
            if (g < bestGain) continue;
            float tie = (g == totalNeed && workScratch.Count > 0)
                ? MaxDistSqWithin(candidates[alt], workScratch, r2)
                : SVec3.DistanceSquared(candidates[alt], targetCenter);
            if (tie < 0f) tie = float.MaxValue;

            if (g > bestGain ||
                (g == bestGain && (tie < bestTie - 1e-6f || (Math.Abs(tie - bestTie) <= 1e-6f && alt < bestAlt))))
            {
                bestGain = g;
                bestAlt = alt;
                bestTie = tie;
            }
        }
    }

    /// <summary>
    /// Bădoiu–Clarkson (2003) 球面极小包围圆心居中：
    /// 把每枚新盾移向其独占覆盖区域（Unique Voronoi Cell）的 Chebyshev 中心，严格保 100% 覆盖并最大化安全裕量。
    /// </summary>
    private static void MinimaxCentering(List<int> chosen, SVec3[] candidates, SphereBucketIndex candBucket,
        SampleCoverTracker tracker, float r2, bool[] isChosen,
        List<int> candScratch, List<SVec3> uncovScratch, CancellationToken ct)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            bool moved = false;
            for (int i = 0; i < chosen.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                int c = chosen[i];
                SVec3 curDir = candidates[c];
                uncovScratch.Clear();
                tracker.CollectUnique(curDir, uncovScratch);
                if (uncovScratch.Count == 0) continue;

                float curMaxD2 = MaxDistSq(curDir, uncovScratch);
                SVec3 center = ComputeMinimaxCenter(uncovScratch);
                candScratch.Clear();
                candBucket.QueryInto(center, 2.5, candScratch);
                if (candScratch.Count == 0) continue;

                int bestAlt = c;
                float bestMaxD2 = curMaxD2 - 1e-5f;
                int step = candScratch.Count > 96 ? (candScratch.Count + 95) / 96 : 1;
                for (int k = 0; k < candScratch.Count; k += step)
                {
                    int alt = candScratch[k];
                    if (alt == c || isChosen[alt]) continue;
                    float d2 = MaxDistSqWithin(candidates[alt], uncovScratch, r2);
                    if (d2 >= 0f && (d2 < bestMaxD2 || (d2 == bestMaxD2 && bestAlt != c && alt < bestAlt)))
                    {
                        bestMaxD2 = d2;
                        bestAlt = alt;
                    }
                }

                if (bestAlt != c)
                {
                    tracker.RemoveShield(curDir);
                    isChosen[c] = false;
                    chosen[i] = bestAlt;
                    isChosen[bestAlt] = true;
                    tracker.AddShield(candidates[bestAlt]);
                    moved = true;
                }
            }
            if (!moved) break;
        }
    }

    /// <summary>
    /// 阶段 6（仅已有盾场景）：流式扫描 41000 独立 Fibonacci 采样找出全部微小洞，
    /// 通过反向洞计数（candBucket.QueryInto）快速补洞到 100%。
    /// </summary>
    private static SVec3[] PatchFineHoles(List<int> chosen, SVec3[] initialDirs, SVec3[] candidates,
        SphereBucketIndex candBucket, SampleCoverTracker tracker, double alphaDeg, float r2,
        bool[] isChosen, List<int> candScratch,
        ref int[]? revStamp, ref int[]? revHits, ref int stamp, CancellationToken ct)
    {
        var holes = CollectFineHolesStreaming(initialDirs, chosen, candidates, alphaDeg, ct);
        if (holes.Count == 0) return Array.Empty<SVec3>();

        var unpatchable = new List<SVec3>();
        while (holes.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            EnsureReverseBuffers(candidates.Length, ref revStamp, ref revHits, ref stamp);
            int[] rStamp = revStamp!;
            int[] rHits = revHits!;
            stamp++;

            int best = -1;
            int bestGain = 0;
            int kept = 0;
            for (int hi = 0; hi < holes.Count; hi++)
            {
                if ((hi & 31) == 0) ct.ThrowIfCancellationRequested();
                SVec3 hole = holes[hi];
                candScratch.Clear();
                candBucket.QueryInto(hole, alphaDeg, candScratch);
                bool anyAvail = false;
                for (int k = 0; k < candScratch.Count; k++)
                {
                    int c = candScratch[k];
                    if (isChosen[c]) continue;
                    anyAvail = true;
                    int h = rStamp[c] == stamp ? rHits[c] + 1 : 1;
                    rStamp[c] = stamp;
                    rHits[c] = h;
                    if (h > bestGain || (h == bestGain && c < best))
                    {
                        bestGain = h;
                        best = c;
                    }
                }
                if (anyAvail) holes[kept++] = hole;
                else unpatchable.Add(hole);
            }
            if (kept < holes.Count) holes.RemoveRange(kept, holes.Count - kept);
            if (best < 0 || bestGain == 0)
            {
                unpatchable.AddRange(holes);
                break;
            }

            chosen.Add(best);
            isChosen[best] = true;
            SVec3 bd = candidates[best];
            tracker.AddShield(bd);

            int rem = 0;
            for (int hi = 0; hi < holes.Count; hi++)
            {
                if (SVec3.DistanceSquared(holes[hi], bd) > r2)
                    holes[rem++] = holes[hi];
            }
            if (rem < holes.Count) holes.RemoveRange(rem, holes.Count - rem);
        }
        return unpatchable.Count == 0 ? Array.Empty<SVec3>() : unpatchable.ToArray();
    }

    /// <summary>流式扫描 41000 独立 Fibonacci 采样（与 FibSphere 公式逐位一致），收集未被任何护盾覆盖的洞。</summary>
    private static List<SVec3> CollectFineHolesStreaming(SVec3[] initialDirs, List<int>? chosen,
        SVec3[] candidates, double alphaDeg, CancellationToken ct)
    {
        const int FineCount = 41000;
        int initLen = initialDirs.Length;
        int chosenLen = chosen?.Count ?? 0;
        var all = new SVec3[initLen + chosenLen];
        for (int i = 0; i < initLen; i++) all[i] = initialDirs[i];
        for (int i = 0; i < chosenLen; i++) all[initLen + i] = candidates[chosen![i]];

        float r = SphereMath.ChordOf(alphaDeg);
        float r2 = r * r;
        int m = all.Length;
        double ga = Math.PI * (3.0 - Math.Sqrt(5.0));
        var holes = new List<SVec3>();

        for (int i = 0; i < FineCount; i++)
        {
            if ((i & 1023) == 0) ct.ThrowIfCancellationRequested();
            double y = 1.0 - 2.0 * (i + 0.5) / FineCount;
            double rad = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double th = ga * i;
            float px = (float)(rad * Math.Cos(th));
            float py = (float)(rad * Math.Sin(th));
            float pz = (float)y;

            bool cov = false;
            for (int k = 0; k < m; k++)
            {
                var c = all[k];
                float dz = pz - c.Z;
                if (dz * dz > r2) continue;
                float dx = px - c.X;
                float dy = py - c.Y;
                if (dx * dx + dy * dy + dz * dz <= r2) { cov = true; break; }
            }
            if (!cov) holes.Add(new SVec3(px, py, pz));
        }
        return holes;
    }

    private static void EnsureReverseBuffers(int candidateCount, ref int[]? revStamp, ref int[]? revHits, ref int stamp)
    {
        if (revStamp == null)
        {
            revStamp = new int[candidateCount];
            revHits = new int[candidateCount];
            stamp = 0;
        }
        else if (stamp >= int.MaxValue - 2)
        {
            Array.Clear(revStamp, 0, revStamp.Length);
            stamp = 0;
        }
    }

    private static SVec3 ComputeCentroid(List<SVec3> pts)
    {
        double sx = 0.0, sy = 0.0, sz = 0.0;
        for (int i = 0; i < pts.Count; i++)
        {
            sx += pts[i].X;
            sy += pts[i].Y;
            sz += pts[i].Z;
        }
        return SVec3.Normalize(new SVec3((float)sx, (float)sy, (float)sz));
    }

    /// <summary>Bădoiu–Clarkson (2003) 球面极小包围圆心（15 步 O(|pts|) 收敛到 Chebyshev 中心）。</summary>
    private static SVec3 ComputeMinimaxCenter(List<SVec3> pts)
    {
        SVec3 x = ComputeCentroid(pts);
        if (pts.Count <= 1) return x;
        for (int t = 1; t <= 15; t++)
        {
            int farIdx = 0;
            float farD2 = -1f;
            for (int i = 0; i < pts.Count; i++)
            {
                float d2 = SVec3.DistanceSquared(x, pts[i]);
                if (d2 > farD2) { farD2 = d2; farIdx = i; }
            }
            float step = 1.0f / (t + 1);
            SVec3 u = pts[farIdx];
            x = SVec3.Normalize(new SVec3(
                x.X + step * (u.X - x.X),
                x.Y + step * (u.Y - x.Y),
                x.Z + step * (u.Z - x.Z)));
        }
        return x;
    }

    /// <summary>两遍最远点法估计点集直径平方（必为真实直径的下界，用于 2→1 快速剪枝）。</summary>
    private static float EstimateDiameterSq(List<SVec3> pts)
    {
        if (pts.Count <= 1) return 0f;
        SVec3 p0 = pts[0];
        int i1 = 0;
        float d1 = -1f;
        for (int i = 1; i < pts.Count; i++)
        {
            float d2 = SVec3.DistanceSquared(p0, pts[i]);
            if (d2 > d1) { d1 = d2; i1 = i; }
        }
        SVec3 p1 = pts[i1];
        float dMax = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            float d2 = SVec3.DistanceSquared(p1, pts[i]);
            if (d2 > dMax) dMax = d2;
        }
        return dMax;
    }

    private static float MaxDistSq(SVec3 dir, List<SVec3> pts)
    {
        float maxD2 = 0f;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int i = 0; i < pts.Count; i++)
        {
            float dx = px - pts[i].X, dy = py - pts[i].Y, dz = pz - pts[i].Z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 > maxD2) maxD2 = d2;
        }
        return maxD2;
    }

    /// <summary>返回 dir 到 pts 全部点的最大距离平方；任一点超出 limitR2 立即返回 -1。</summary>
    private static float MaxDistSqWithin(SVec3 dir, List<SVec3> pts, float limitR2)
    {
        float maxD2 = 0f;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int i = 0; i < pts.Count; i++)
        {
            float dx = px - pts[i].X, dy = py - pts[i].Y, dz = pz - pts[i].Z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 > limitR2) return -1f;
            if (d2 > maxD2) maxD2 = d2;
        }
        return maxD2;
    }

    /// <summary>
    /// 暴力参照（低速）：忠实复现原始分阶段求解管线（纯线性扫描构建 ulong 位掩码，不依赖任何空间分桶索引）。
    /// 用于回归对比验证优化求解器的盾数、覆盖率与加速比。
    /// </summary>
    public static CoverResult SolveBruteForce(SVec3[] candidates, SVec3[] samples, double alphaDeg,
        string? seedName = null, double seedRepairDeg = 8.0, SVec3[]? initialDirs = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = new CoverResult();
        if (samples.Length == 0)
        {
            result.Coverage = 1.0;
            return result;
        }

        int words = Words(samples.Length);
        float r = SphereMath.ChordOf(alphaDeg);
        float r2 = r * r;

        // 纯线性扫描构建平铺 ulong[候选数 × 块数] 掩码（无 SphereBucketIndex）
        var masks = new ulong[candidates.Length * words];
        for (int i = 0; i < candidates.Length; i++)
        {
            if ((i & 63) == 0) ct.ThrowIfCancellationRequested();
            var ci = candidates[i];
            int b = i * words;
            for (int j = 0; j < samples.Length; j++)
            {
                if (SVec3.DistanceSquared(samples[j], ci) <= r2)
                    masks[b + (j >> 6)] |= 1UL << (j & 63);
            }
        }

        var uncovered = new ulong[words];
        for (int w = 0; w < words; w++) uncovered[w] = ~0UL;
        int tail = samples.Length & 63;
        if (tail != 0) uncovered[words - 1] &= (1UL << tail) - 1UL;

        var chosen = new List<int>();
        var nCov = new ulong[words];
        var initMask = new ulong[words];

        // ---- 阶段 0：初始覆盖源（纯线性扫描）----
        if (initialDirs != null && initialDirs.Length > 0)
        {
            foreach (var dir in initialDirs)
            {
                ct.ThrowIfCancellationRequested();
                for (int j = 0; j < samples.Length; j++)
                {
                    if (SVec3.DistanceSquared(samples[j], dir) <= r2)
                    {
                        int w = j >> 6;
                        ulong bit = 1UL << (j & 63);
                        initMask[w] |= bit;
                        nCov[w] |= bit;
                        uncovered[w] &= ~bit;
                    }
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

        // ---- 阶段 1+2：种子 + 修复（纯线性扫描）----
        int skippedSeeds = 0;
        if (seedName != null)
        {
            SVec3[] seeds = GetSeeds(seedName, out _, out _);
            float repairR = SphereMath.ChordOf(seedRepairDeg);
            float repairR2 = repairR * repairR;
            var nearAll = new List<int>();
            foreach (var s in seeds)
            {
                ct.ThrowIfCancellationRequested();
                bool nearExisting = false;
                if (initialDirs != null)
                {
                    for (int k = 0; k < initialDirs.Length; k++)
                    {
                        if (SVec3.DistanceSquared(initialDirs[k], s) <= r2)
                        {
                            nearExisting = true;
                            break;
                        }
                    }
                }
                if (nearExisting) { skippedSeeds++; continue; }

                int best = -1;
                float bestD = float.MaxValue;
                nearAll.Clear();
                for (int c = 0; c < candidates.Length; c++)
                {
                    float d = SVec3.DistanceSquared(candidates[c], s);
                    if (d <= repairR2)
                    {
                        nearAll.Add(c);
                        if (d < bestD) { bestD = d; best = c; }
                    }
                }
                if (best < 0 || GainOf(best) == 0)
                {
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

        // ---- 阶段 3：松弛优化（纯线性扫描 3° 邻域；合并 initMask）----
        float relaxR = SphereMath.ChordOf(3.0);
        float relaxR2 = relaxR * relaxR;
        bool improved = true;
        var others = new ulong[words];
        while (improved)
        {
            improved = false;
            for (int i = 0; i < chosen.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                int c = chosen[i];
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
                var curDir = candidates[c];
                for (int alt = 0; alt < candidates.Length; alt++)
                {
                    if (SVec3.DistanceSquared(candidates[alt], curDir) > relaxR2) continue;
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

        // ---- 阶段 4：贪心补漏（活跃候选池线性扫描）----
        var active = new List<int>(candidates.Length);
        for (int i = 0; i < candidates.Length; i++) active.Add(i);
        int uncoveredCount = 0;
        for (int w = 0; w < words; w++) uncoveredCount += PopCount(uncovered[w]);
        while (uncoveredCount > 0)
        {
            ct.ThrowIfCancellationRequested();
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
                        if (bestGain >= uncoveredCount) break;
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

        // ---- 阶段 5：删除测试（合并 initMask）----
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

        // ---- 阶段 6：密集采样收尾补洞（仅已有盾场景，纯线性扫描）----
        if (initialDirs != null && initialDirs.Length > 0)
        {
            var fine = SphereMath.FibSphere(41000);
            var fineCov = new bool[fine.Length];
            foreach (var dir in initialDirs)
            {
                ct.ThrowIfCancellationRequested();
                for (int j = 0; j < fine.Length; j++)
                    if (!fineCov[j] && SVec3.DistanceSquared(fine[j], dir) <= r2) fineCov[j] = true;
            }
            foreach (int c in chosen)
            {
                ct.ThrowIfCancellationRequested();
                var cd = candidates[c];
                for (int j = 0; j < fine.Length; j++)
                    if (!fineCov[j] && SVec3.DistanceSquared(fine[j], cd) <= r2) fineCov[j] = true;
            }

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var holes = new List<int>();
                for (int j = 0; j < fineCov.Length; j++)
                    if (!fineCov[j]) holes.Add(j);
                if (holes.Count == 0) break;

                int best = -1, bestGain = 0;
                for (int c = 0; c < candidates.Length; c++)
                {
                    if ((c & 1023) == 0) ct.ThrowIfCancellationRequested();
                    if (chosen.Contains(c)) continue;
                    var cd = candidates[c];
                    int g = 0;
                    for (int hi = 0; hi < holes.Count; hi++)
                        if (SVec3.DistanceSquared(fine[holes[hi]], cd) <= r2) g++;
                    if (g > bestGain) { bestGain = g; best = c; }
                }
                if (best < 0 || bestGain == 0) break;
                chosen.Add(best);
                var bd = candidates[best];
                for (int j = 0; j < fine.Length; j++)
                    if (!fineCov[j] && SVec3.DistanceSquared(fine[j], bd) <= r2) fineCov[j] = true;
            }

            var holes2 = new List<SVec3>();
            for (int j = 0; j < fineCov.Length; j++)
                if (!fineCov[j]) holes2.Add(fine[j]);
            result.DebugHoles = holes2.ToArray();
        }

        // ---- 组装结果 ----
        result.DebugSkippedSeeds = skippedSeeds;
        Array.Copy(initMask, nCov, words);
        foreach (int c in chosen)
        {
            result.Chosen.Add(c);
            result.ChosenDirs.Add(candidates[c]);
            int b = c * words;
            for (int w = 0; w < words; w++) nCov[w] |= masks[b + w];
        }
        int covered = 0;
        for (int w = 0; w < words; w++) covered += PopCount(nCov[w]);
        result.Coverage = (double)covered / samples.Length;
        return result;
    }

    /// <summary>独立验证：流式生成 Fibonacci 采样（与 FibSphere 逐位一致），命中首个护盾即早退，零大数组分配。</summary>
    public static double Verify(SVec3[] chosenDirs, double alphaDeg, int nIndep, CancellationToken ct = default)
    {
        if (nIndep <= 0) return 0.0;
        if (chosenDirs == null || chosenDirs.Length == 0)
        {
            ct.ThrowIfCancellationRequested();
            return 0.0;
        }

        float r = SphereMath.ChordOf(alphaDeg);
        float r2 = r * r;
        int m = chosenDirs.Length;
        double ga = Math.PI * (3.0 - Math.Sqrt(5.0));
        int covered = 0;

        for (int i = 0; i < nIndep; i++)
        {
            if ((i & 1023) == 0) ct.ThrowIfCancellationRequested();
            double y = 1.0 - 2.0 * (i + 0.5) / nIndep;
            double rad = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double th = ga * i;
            float px = (float)(rad * Math.Cos(th));
            float py = (float)(rad * Math.Sin(th));
            float pz = (float)y;

            for (int k = 0; k < m; k++)
            {
                var c = chosenDirs[k];
                float dz = pz - c.Z;
                if (dz * dz > r2) continue;
                float dx = px - c.X;
                float dy = py - c.Y;
                if (dx * dx + dy * dy + dz * dz <= r2)
                {
                    covered++;
                    break;
                }
            }
        }
        return (double)covered / nIndep;
    }

    /// <summary>暴力参照（低速）：生成完整 FibSphere(nIndep) 并纯线性扫描全部护盾，与 <see cref="Verify"/> 逐位一致。</summary>
    public static double VerifyBruteForce(SVec3[] chosenDirs, double alphaDeg, int nIndep, CancellationToken ct = default)
    {
        if (nIndep <= 0) return 0.0;
        ct.ThrowIfCancellationRequested();
        var indep = SphereMath.FibSphere(nIndep);
        if (chosenDirs == null || chosenDirs.Length == 0) return 0.0;

        float r = SphereMath.ChordOf(alphaDeg);
        float r2 = r * r;
        int covered = 0;
        for (int i = 0; i < indep.Length; i++)
        {
            if ((i & 1023) == 0) ct.ThrowIfCancellationRequested();
            var p = indep[i];
            for (int k = 0; k < chosenDirs.Length; k++)
            {
                if (SVec3.DistanceSquared(p, chosenDirs[k]) <= r2)
                {
                    covered++;
                    break;
                }
            }
        }
        return (double)covered / indep.Length;
    }

    /// <summary>
    /// 计算该纬圈的等弧长经度点数：保证经向大圆弧距 ≤ gridDeg 且为 4 的倍数（契合 8/20 盾 4 重对称）；
    /// 两极（cosLat &lt; 1e-6）仅生成 1 点，消除旧网格在 ±90° 的 360/720 倍重复极点。
    /// </summary>
    private static int ComputeLonCount(double cosLat, double gridDeg)
    {
        if (cosLat < 1e-6) return 1;
        int q = Math.Max(1, (int)Math.Ceiling(90.0 * cosLat / gridDeg - 1e-9));
        return q * 4;
    }

    private static void SplitExtraZones(BlockedZone[]? extraZones,
        out SVec3[]? smallDirs, out float[]? smallChordSq, out double maxSmallDeg,
        out SVec3[]? largeDirs, out double[]? largeCos)
    {
        smallDirs = null;
        smallChordSq = null;
        maxSmallDeg = 0.0;
        largeDirs = null;
        largeCos = null;
        if (extraZones == null || extraZones.Length == 0) return;

        var sd = new List<SVec3>(extraZones.Length);
        var sc = new List<float>(extraZones.Length);
        var ld = new List<SVec3>();
        var lc = new List<double>();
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
                ld.Add(extraZones[k].Dir);
                lc.Add(Math.Cos(r * DegToRad));
            }
        }
        if (sd.Count > 0)
        {
            smallDirs = sd.ToArray();
            smallChordSq = sc.ToArray();
        }
        if (ld.Count > 0)
        {
            largeDirs = ld.ToArray();
            largeCos = lc.ToArray();
        }
    }

    /// <summary>构建球面等弧长候选网格，剔除禁点膨胀区。
    /// 建筑等禁点按 inflateDeg 剔除；矿脉按 veinInflateDeg 独立剔除（两套膨胀互不影响）。</summary>
    public static SVec3[] BuildCandidates(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, CancellationToken ct = default)
        => BuildCandidates(gridDeg, blocked, inflateDeg, veinBlocked, veinInflateDeg, null, ct);

    /// <summary>构建球面等弧长候选网格，剔除禁点膨胀区及额外变半径禁区（如黑雾核心/引怪圈）。</summary>
    public static SVec3[] BuildCandidates(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, BlockedZone[]? extraZones, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var list = new List<SVec3>();
        // 禁点自适应分桶（>20000 用 24 格，否则 16 格），变半径小禁区使用按桶重排的 AnyZoneHit
        SphereBucketIndex? bIdx = blocked.Length > 0 && inflateDeg > 0.0
            ? new SphereBucketIndex(blocked, BucketResolution(blocked.Length)) : null;
        SphereBucketIndex? vIdx = veinBlocked.Length > 0 && veinInflateDeg > 0.0
            ? new SphereBucketIndex(veinBlocked, BucketResolution(veinBlocked.Length)) : null;

        SplitExtraZones(extraZones, out var smallDirs, out var smallChordSq, out double maxSmallDeg,
            out var largeDirs, out var largeCos);
        SphereBucketIndex? smallIdx = smallDirs != null
            ? new SphereBucketIndex(smallDirs, smallChordSq, BucketResolution(smallDirs.Length)) : null;

        for (double lat = -90.0; lat <= 90.0 + 1e-9; lat += gridDeg)
        {
            ct.ThrowIfCancellationRequested();
            double latRad = lat * DegToRad;
            double cosLat = Math.Cos(latRad);
            double sinLat = Math.Sin(latRad);
            int nLon = ComputeLonCount(cosLat, gridDeg);
            double lonStep = 360.0 / nLon;

            for (int li = 0; li < nLon; li++)
            {
                double lonRad = li * lonStep * DegToRad;
                var v = new SVec3(
                    (float)(cosLat * Math.Cos(lonRad)),
                    (float)(cosLat * Math.Sin(lonRad)),
                    (float)sinLat);

                if (bIdx != null && bIdx.AnyHit(v, inflateDeg)) continue;
                if (vIdx != null && vIdx.AnyHit(v, veinInflateDeg)) continue;
                if (smallIdx != null && smallIdx.AnyZoneHit(v, maxSmallDeg)) continue;
                if (largeDirs != null)
                {
                    bool hitLarge = false;
                    for (int k = 0; k < largeDirs.Length; k++)
                    {
                        if (SVec3.Dot(v, largeDirs[k]) >= largeCos![k]) { hitLarge = true; break; }
                    }
                    if (hitLarge) continue;
                }
                list.Add(v);
            }
        }
        return list.ToArray();
    }

    /// <summary>暴力参照（低速）：与 <see cref="BuildCandidates(double, SVec3[], double, SVec3[], double, CancellationToken)"/> 使用同一候选网格，纯线性过滤。</summary>
    public static SVec3[] BuildCandidatesBruteForce(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, CancellationToken ct = default)
        => BuildCandidatesBruteForce(gridDeg, blocked, inflateDeg, veinBlocked, veinInflateDeg, null, ct);

    /// <summary>暴力参照（低速）：与 <see cref="BuildCandidates(double, SVec3[], double, SVec3[], double, BlockedZone[]?, CancellationToken)"/> 使用同一候选网格，纯线性距离/点积过滤，用于逐点一致性验证。</summary>
    public static SVec3[] BuildCandidatesBruteForce(double gridDeg, SVec3[] blocked, double inflateDeg,
        SVec3[] veinBlocked, double veinInflateDeg, BlockedZone[]? extraZones, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var list = new List<SVec3>();
        float bR = inflateDeg > 0.0 ? SphereMath.ChordOf(inflateDeg) : 0f;
        float bR2 = bR * bR;
        float vR = veinInflateDeg > 0.0 ? SphereMath.ChordOf(veinInflateDeg) : 0f;
        float vR2 = vR * vR;

        SplitExtraZones(extraZones, out var smallDirs, out var smallChordSq, out _,
            out var largeDirs, out var largeCos);

        for (double lat = -90.0; lat <= 90.0 + 1e-9; lat += gridDeg)
        {
            ct.ThrowIfCancellationRequested();
            double latRad = lat * DegToRad;
            double cosLat = Math.Cos(latRad);
            double sinLat = Math.Sin(latRad);
            int nLon = ComputeLonCount(cosLat, gridDeg);
            double lonStep = 360.0 / nLon;

            for (int li = 0; li < nLon; li++)
            {
                if ((li & 63) == 0) ct.ThrowIfCancellationRequested();
                double lonRad = li * lonStep * DegToRad;
                var v = new SVec3(
                    (float)(cosLat * Math.Cos(lonRad)),
                    (float)(cosLat * Math.Sin(lonRad)),
                    (float)sinLat);

                bool hit = false;
                if (bR2 > 0f)
                {
                    for (int k = 0; k < blocked.Length; k++)
                    {
                        if (SVec3.DistanceSquared(blocked[k], v) <= bR2) { hit = true; break; }
                    }
                }
                if (hit) continue;

                if (vR2 > 0f)
                {
                    for (int k = 0; k < veinBlocked.Length; k++)
                    {
                        if (SVec3.DistanceSquared(veinBlocked[k], v) <= vR2) { hit = true; break; }
                    }
                }
                if (hit) continue;

                if (smallDirs != null)
                {
                    for (int k = 0; k < smallDirs.Length; k++)
                    {
                        if (SVec3.DistanceSquared(smallDirs[k], v) <= smallChordSq![k]) { hit = true; break; }
                    }
                }
                if (hit) continue;

                if (largeDirs != null)
                {
                    for (int k = 0; k < largeDirs.Length; k++)
                    {
                        if (SVec3.Dot(v, largeDirs[k]) >= largeCos![k]) { hit = true; break; }
                    }
                }
                if (hit) continue;

                list.Add(v);
            }
        }
        return list.ToArray();
    }
}
