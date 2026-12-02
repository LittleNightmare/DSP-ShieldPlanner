using System;
using System.Collections.Generic;
using System.Threading;

namespace DSP.ShieldPlanner.Solver;

/// <summary>精确 ComputeShader 评估报告（复现游戏 fieldGenerateShader，Game Y-up 坐标）。</summary>
public sealed class SimReport
{
    public double FillRatio;
    public double DefenceRatio;
    public long FillSum;
    public long DefSum;
    public long MaxSum;
    public int WorstFillIdx = -1;
    public float WorstFillVal = 1f;
    public int WorstDefIdx = -1;
    public float WorstDefVal = 1f;
    public List<int> DeficientFillIndices = new();
    public List<int> DeficientDefIndices = new();
}

/// <summary>精确 Shader 补洞 + 剪枝结果。</summary>
public sealed class RefineResult
{
    public List<SVec3> Dirs = new();
    public SimReport FinalReport = new();
    public int AddedCount;
    public int PrunedCount;
}

/// <summary>精确单塔必要性/冗余评估结果。</summary>
public sealed class RedundancyReport
{
    public double[] FillDrops = Array.Empty<double>();
    public double[] DefDrops = Array.Empty<double>();
    public List<int> RedundantIndices = new();
}

/// <summary>
/// DSP 星球护盾 ComputeShader（fieldGenerateShader）精确仿真器。
/// 全部方向输入与网格顶点均采用游戏坐标系（Game Y-up 单位向量）。
/// 纯 BCL 实现，零 Unity 依赖。
/// </summary>
public static class ATFieldSim
{
    private const float FieldAltitude = 60.8f;
    private const float TowerOffset = 0.2f;
    private const float TangentStep = 12.5f;

    /// <summary>计算空间单点的护盾场强（0..1，平滑 smax 融合 + 三次 Hermite 平滑三次方）。</summary>
    public static float EvalPoint(float px, float py, float pz, SVec3[] genPositions, float invHalfR, float k)
    {
        float acc = 0f;
        for (int i = 0; i < genPositions.Length; i++)
        {
            var g = genPositions[i];
            float dx = px - g.X;
            float dy = py - g.Y;
            float dz = pz - g.Z;
            float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) * invHalfR;
            float s = d < 0f ? 0f : (d > 1f ? 1f : d);
            float a = 1f - d * d;
            float b = 1f - d;
            float cur = a + s * (b - a);
            float h = 0.5f - 0.5f * (cur - acc) / k;
            if (h < 0f) h = 0f;
            else if (h > 1f) h = 1f;
            acc = cur + h * (acc - cur) + k * h * (1f - h);
        }
        float v = acc < 0f ? 0f : (acc > 1f ? 1f : acc);
        v = v * v * (3f - 2f * v);
        return v * v * v;
    }

    /// <summary>评估单个物理网格顶点（Game Y-up 单位向量）的满盾填充整数分与防降落整数分（0..1000）。</summary>
    public static void EvaluateVertex(SVec3 n, SVec3[] genPositions, float planetRadius, float invHalfR, float k,
        out int fillInt, out int defInt, out float fillF0, out float defF)
    {
        float t1x, t1y, t1z;
        if (Math.Abs(n.Y) < 0.999999f)
        {
            float l = (float)Math.Sqrt(n.Z * n.Z + n.X * n.X);
            float inv = l > 1e-8f ? 1f / l : 1f;
            t1x = -n.Z * inv;
            t1y = 0f;
            t1z = n.X * inv;
        }
        else
        {
            float l = (float)Math.Sqrt(n.Y * n.Y + n.X * n.X);
            float inv = l > 1e-8f ? 1f / l : 1f;
            t1x = n.Y * inv;
            t1y = -n.X * inv;
            t1z = 0f;
        }

        float t2x = n.Y * t1z - n.Z * t1y;
        float t2y = n.Z * t1x - n.X * t1z;
        float t2z = n.X * t1y - n.Y * t1x;
        float l2 = (float)Math.Sqrt(t2x * t2x + t2y * t2y + t2z * t2z);
        if (l2 > 1e-8f)
        {
            float inv2 = 1f / l2;
            t2x *= inv2;
            t2y *= inv2;
            t2z *= inv2;
        }

        float cx = n.X * planetRadius;
        float cy = n.Y * planetRadius;
        float cz = n.Z * planetRadius;

        float vc = EvalPoint(cx, cy, cz, genPositions, invHalfR, k);
        float v1 = EvalPoint(cx - TangentStep * t1x, cy - TangentStep * t1y, cz - TangentStep * t1z, genPositions, invHalfR, k);
        float v2 = EvalPoint(cx + TangentStep * t1x, cy + TangentStep * t1y, cz + TangentStep * t1z, genPositions, invHalfR, k);
        float v3 = EvalPoint(cx - TangentStep * t2x, cy - TangentStep * t2y, cz - TangentStep * t2z, genPositions, invHalfR, k);
        float v4 = EvalPoint(cx + TangentStep * t2x, cy + TangentStep * t2y, cz + TangentStep * t2z, genPositions, invHalfR, k);

        float avg = 0.5f * vc + 0.125f * (v1 + v2 + v3 + v4);
        fillF0 = avg * 1.005f - 0.0025f;
        if (fillF0 < 0f) fillF0 = 0f;
        else if (fillF0 > 1f) fillF0 = 1f;
        fillInt = (int)(fillF0 * 1000f + 0.5f);

        float defLen = planetRadius + FieldAltitude * vc;
        if (defLen < planetRadius + 4.5f) defLen *= 0.96f;
        defF = (defLen - (planetRadius - 5.0f)) * 0.1f;
        if (defF < 0f) defF = 0f;
        else if (defF > 1f) defF = 1f;
        defInt = (int)(defF * 1000f + 0.5f);
    }

    private static SVec3[] ToGenPositions(IReadOnlyList<SVec3> unitGameDirs, float genRadius)
    {
        var arr = new SVec3[unitGameDirs.Count];
        for (int i = 0; i < unitGameDirs.Count; i++)
        {
            var d = SVec3.Normalize(unitGameDirs[i]);
            arr[i] = new SVec3(d.X * genRadius, d.Y * genRadius, d.Z * genRadius);
        }
        return arr;
    }

    /// <summary>完整评估全部网格顶点，输出精确的 FillRatio 与 DefenceRatio。</summary>
    public static SimReport Evaluate(IReadOnlyList<SVec3> unitGameDirs, SVec3[] meshGameVerts,
        float planetRadius = 200f, float k = 2.1f, CancellationToken ct = default)
    {
        var report = new SimReport();
        if (meshGameVerts.Length == 0) return report;

        float genRadius = planetRadius + TowerOffset;
        float invHalfR = 1.0f / (0.5f * planetRadius);
        float effK = k > 0.01f ? k : 2.1f;
        var gens = ToGenPositions(unitGameDirs, genRadius);

        long maxSum = (long)meshGameVerts.Length * 1000L;
        report.MaxSum = maxSum;

        if (gens.Length == 0)
        {
            report.WorstFillIdx = 0;
            report.WorstFillVal = 0f;
            report.WorstDefIdx = 0;
            report.WorstDefVal = 0f;
            for (int i = 0; i < meshGameVerts.Length; i++)
            {
                report.DeficientFillIndices.Add(i);
                report.DeficientDefIndices.Add(i);
            }
            return report;
        }

        long fillSum = 0;
        long defSum = 0;
        for (int i = 0; i < meshGameVerts.Length; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            EvaluateVertex(meshGameVerts[i], gens, planetRadius, invHalfR, effK,
                out int fillInt, out int defInt, out float fillF0, out float defF);
            fillSum += fillInt;
            defSum += defInt;
            if (fillInt < 1000)
                report.DeficientFillIndices.Add(i);
            if (defInt < 1000)
                report.DeficientDefIndices.Add(i);
            if (fillF0 < report.WorstFillVal)
            {
                report.WorstFillVal = fillF0;
                report.WorstFillIdx = i;
            }
            if (defF < report.WorstDefVal)
            {
                report.WorstDefVal = defF;
                report.WorstDefIdx = i;
            }
        }

        report.FillSum = fillSum;
        report.DefSum = defSum;
        report.FillRatio = (double)fillSum / maxSum;
        report.DefenceRatio = (double)defSum / maxSum;
        return report;
    }

    /// <summary>
    /// 在求解器基础选点（chosenGameDirs）之上，用精确 shader 仿真执行补洞（直到 100% 或无可用候选）
    /// 并随后从后往前剪枝掉不影响完整度的冗余新盾。
    /// </summary>
    public static RefineResult RefineAndPrune(
        List<SVec3> chosenGameDirs,
        SVec3[] initialGameDirs,
        SVec3[] candGameDirs,
        SVec3[] meshGameVerts,
        bool fullShield,
        float planetRadius = 200f,
        float k = 2.1f,
        int maxPatch = 12,
        CancellationToken ct = default)
    {
        var chosen = new List<SVec3>(chosenGameDirs.Count);
        foreach (var d in chosenGameDirs) chosen.Add(SVec3.Normalize(d));

        if (meshGameVerts.Length == 0)
        {
            return new RefineResult
            {
                Dirs = chosen,
                FinalReport = new SimReport(),
            };
        }

        float effK = k > 0.01f ? k : 2.1f;
        float genRadius = planetRadius + TowerOffset;
        float invHalfR = 1.0f / (0.5f * planetRadius);

        List<SVec3> BuildCombined(List<SVec3> curChosen, int skipIdx = -1)
        {
            var list = new List<SVec3>(initialGameDirs.Length + curChosen.Count);
            for (int i = 0; i < initialGameDirs.Length; i++) list.Add(initialGameDirs[i]);
            for (int i = 0; i < curChosen.Count; i++)
                if (i != skipIdx) list.Add(curChosen[i]);
            return list;
        }

        int addedCount = 0;
        SphereBucketIndex? candBucket = candGameDirs.Length > 0 ? new SphereBucketIndex(candGameDirs, 16) : null;

        // ---- 阶段 A：精确 shader 补洞 ----
        for (int step = 0; step < maxPatch && candBucket != null; step++)
        {
            ct.ThrowIfCancellationRequested();
            var combined = BuildCombined(chosen);
            var report = Evaluate(combined, meshGameVerts, planetRadius, effK, ct);
            bool reached = fullShield ? (report.FillSum >= report.MaxSum) : (report.DefSum >= report.MaxSum);
            if (reached) break;

            var deficient = fullShield ? report.DeficientFillIndices : report.DeficientDefIndices;
            int worstIdx = fullShield ? report.WorstFillIdx : report.WorstDefIdx;
            if (worstIdx < 0 || deficient.Count == 0) break;

            var worstVert = meshGameVerts[worstIdx];
            var near = candBucket.Query(worstVert, 42.0);
            if (near.Count == 0) break;

            var valid = new List<(float dist2, SVec3 dir)>();
            foreach (int ci in near)
            {
                var c = candGameDirs[ci];
                bool tooClose = false;
                for (int i = 0; i < initialGameDirs.Length; i++)
                {
                    if (SphereMath.AngleDeg(c, initialGameDirs[i]) < 3.0) { tooClose = true; break; }
                }
                if (!tooClose)
                {
                    for (int i = 0; i < chosen.Count; i++)
                    {
                        if (SphereMath.AngleDeg(c, chosen[i]) < 3.0) { tooClose = true; break; }
                    }
                }
                if (!tooClose)
                    valid.Add((SVec3.DistanceSquared(c, worstVert), c));
            }
            if (valid.Count == 0) break;

            valid.Sort((a, b) => a.dist2.CompareTo(b.dist2));

            // 选取最多 48 个代表候选：前 24 个最近点 + 后续均匀跨度 24 个点
            var sampleCands = new List<SVec3>(48);
            int firstTake = Math.Min(24, valid.Count);
            for (int i = 0; i < firstTake; i++) sampleCands.Add(valid[i].dir);
            if (valid.Count > firstTake)
            {
                int rem = valid.Count - firstTake;
                int extraTake = Math.Min(24, rem);
                for (int i = 0; i < extraTake; i++)
                {
                    int idx = firstTake + (int)((long)i * rem / extraTake);
                    sampleCands.Add(valid[idx].dir);
                }
            }

            // 计算当前未达标顶点子集的得分基准
            var baseGens = ToGenPositions(combined, genRadius);
            long baseSubSum = 0;
            double baseFloatSum = 0.0;
            foreach (int vi in deficient)
            {
                EvaluateVertex(meshGameVerts[vi], baseGens, planetRadius, invHalfR, effK,
                    out int fi, out int di, out float ff, out float df);
                baseSubSum += fullShield ? fi : di;
                baseFloatSum += fullShield ? ff : df;
            }

            SVec3? bestCand = null;
            long bestSubSum = baseSubSum;
            double bestFloatSum = baseFloatSum;

            var trialGens = new SVec3[baseGens.Length + 1];
            Array.Copy(baseGens, trialGens, baseGens.Length);

            foreach (var c in sampleCands)
            {
                ct.ThrowIfCancellationRequested();
                var cn = SVec3.Normalize(c);
                trialGens[baseGens.Length] = new SVec3(cn.X * genRadius, cn.Y * genRadius, cn.Z * genRadius);
                long subSum = 0;
                double floatSum = 0.0;
                foreach (int vi in deficient)
                {
                    EvaluateVertex(meshGameVerts[vi], trialGens, planetRadius, invHalfR, effK,
                        out int fi, out int di, out float ff, out float df);
                    subSum += fullShield ? fi : di;
                    floatSum += fullShield ? ff : df;
                }
                if (subSum > bestSubSum || (subSum == bestSubSum && floatSum > bestFloatSum + 1e-4))
                {
                    bestSubSum = subSum;
                    bestFloatSum = floatSum;
                    bestCand = cn;
                }
            }

            if (bestCand == null || (bestSubSum <= baseSubSum && bestFloatSum <= baseFloatSum + 1e-4))
                break;

            chosen.Add(bestCand.Value);
            addedCount++;
        }

        // ---- 阶段 B：精确 shader 剪枝（绝不删除已有盾，只检查新盾）----
        var baseAfterPatch = Evaluate(BuildCombined(chosen), meshGameVerts, planetRadius, effK, ct);
        long targetFillSum = baseAfterPatch.FillSum;
        long targetDefSum = baseAfterPatch.DefSum;
        int prunedCount = 0;

        bool removedAny = true;
        while (removedAny && chosen.Count > 0)
        {
            removedAny = false;
            for (int i = chosen.Count - 1; i >= 0; i--)
            {
                ct.ThrowIfCancellationRequested();
                var testReport = Evaluate(BuildCombined(chosen, i), meshGameVerts, planetRadius, effK, ct);
                bool ok = fullShield
                    ? (testReport.FillSum >= targetFillSum && testReport.DefSum >= targetDefSum)
                    : (testReport.DefSum >= targetDefSum);
                if (ok)
                {
                    chosen.RemoveAt(i);
                    prunedCount++;
                    removedAny = true;
                }
            }
        }

        var finalReport = Evaluate(BuildCombined(chosen), meshGameVerts, planetRadius, effK, ct);
        return new RefineResult
        {
            Dirs = chosen,
            FinalReport = finalReport,
            AddedCount = addedCount,
            PrunedCount = prunedCount,
        };
    }

    /// <summary>精确计算移除每座塔后对完整度与防降落覆盖的跌落值（用于诊断与测试）。</summary>
    public static RedundancyReport FindRedundantTowers(IReadOnlyList<SVec3> allGameDirs, SVec3[] meshGameVerts,
        float planetRadius = 200f, float k = 2.1f)
    {
        int n = allGameDirs.Count;
        var res = new RedundancyReport
        {
            FillDrops = new double[n],
            DefDrops = new double[n],
        };
        if (n == 0 || meshGameVerts.Length == 0) return res;

        var full = Evaluate(allGameDirs, meshGameVerts, planetRadius, k);
        var without = new List<SVec3>(n - 1);
        for (int i = 0; i < n; i++)
        {
            without.Clear();
            for (int j = 0; j < n; j++)
                if (j != i) without.Add(allGameDirs[j]);
            var r = Evaluate(without, meshGameVerts, planetRadius, k);
            double fDrop = Math.Max(0.0, full.FillRatio - r.FillRatio);
            double dDrop = Math.Max(0.0, full.DefenceRatio - r.DefenceRatio);
            res.FillDrops[i] = fDrop;
            res.DefDrops[i] = dDrop;
            if (fDrop <= 1e-6 && dDrop <= 1e-6)
                res.RedundantIndices.Add(i);
        }
        return res;
    }
}
