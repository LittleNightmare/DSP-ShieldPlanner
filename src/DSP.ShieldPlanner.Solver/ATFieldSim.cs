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
/// <para>
/// 提供精确代数剪枝 + 预计算切平面采样 + 前缀检查点留一加速的正式实现，
/// 同时永久保留 <c>*BruteForce</c> 原始暴力实现作为独立对比验证基准。
/// </para>
/// </summary>
public static class ATFieldSim
{
    private const float FieldAltitude = 60.8f;
    private const float TowerOffset = 0.2f;
    private const float TangentStep = 12.5f;

    // 精确代数截断保护余量（远大于 float32 舍入误差，绝不误跳过 h < 1 的塔）
    private const float CutoffMargin = 1e-3f;

    // 多建造序满盾达标阈值：>= 99.995% 在游戏内显示为 100.00%（干净 20 盾在真实全局排列下实测 99.9994%）
    public const double MultiOrderFullTargetRatio = 0.99995;

    // 阶段 C（Shader 精确 Ruin-and-Recreate LNS）开销上限
    private const int MaxRuinDeficit = 250;
    private const int MaxDropTriesPerPass = 5;
    private const int MaxSuccessfulDrops = 6;
    private const int MaxNeighbors = 3;
    private const int MaxCoordRounds = 2;
    private const int MaxMoveCands = 32;

    /// <summary>
    /// 网格顶点 5 点切平面采样坐标的预计算平铺表（SoA，每顶点 5 点：中心 + ±t1 + ±t2）。
    /// 坐标生成公式与 <see cref="EvaluateVertex"/> 逐位一致，供多次评估/补洞/剪枝/冗余检测复用。
    /// </summary>
    internal sealed class MeshSamples
    {
        public readonly int VertexCount;
        public readonly float PlanetRadius;
        public readonly float[] Px;
        public readonly float[] Py;
        public readonly float[] Pz;

        public MeshSamples(SVec3[] meshGameVerts, float planetRadius)
        {
            int vCount = meshGameVerts.Length;
            VertexCount = vCount;
            PlanetRadius = planetRadius;
            int total = vCount * 5;
            Px = new float[total];
            Py = new float[total];
            Pz = new float[total];

            for (int i = 0; i < vCount; i++)
            {
                var n = meshGameVerts[i];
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

                int b = i * 5;
                Px[b] = cx;
                Py[b] = cy;
                Pz[b] = cz;

                Px[b + 1] = cx - TangentStep * t1x;
                Py[b + 1] = cy - TangentStep * t1y;
                Pz[b + 1] = cz - TangentStep * t1z;

                Px[b + 2] = cx + TangentStep * t1x;
                Py[b + 2] = cy + TangentStep * t1y;
                Pz[b + 2] = cz + TangentStep * t1z;

                Px[b + 3] = cx - TangentStep * t2x;
                Py[b + 3] = cy - TangentStep * t2y;
                Pz[b + 3] = cz - TangentStep * t2z;

                Px[b + 4] = cx + TangentStep * t2x;
                Py[b + 4] = cy + TangentStep * t2y;
                Pz[b + 4] = cz + TangentStep * t2z;
            }
        }
    }

    /// <summary>
    /// 阶段 B / 阶段 C 共用的单遍前向检查点状态（仅记录新盾区间 initCount..m-1 的前缀 accBefore 与受影响顶点）。
    /// 注意：顺序 smax 不可结合，严禁重排塔序或用前缀+后缀合并，只能从 accBefore[i] 续跑 i+1..m-1。
    /// </summary>
    private sealed class ChosenForwardState
    {
        public readonly int ChosenCount;
        public readonly int SamplesPerVert;
        public readonly float[] FullVals;
        public readonly int[] BaseFillInt;
        public readonly int[] BaseDefInt;
        public readonly long BaseFillSum;
        public readonly long BaseDefSum;
        public readonly float[] AccBefore;      // 长度 V * spv * C，索引 (v * spv + s) * C + c
        public readonly byte[] SampleTouched;   // 长度 V * spv * C，1 表示塔 c 在饱和前对该样本有 h < 1 贡献
        public readonly int[][] AffectedVerts;  // 每座新盾受影响顶点列表，按距该盾由近到远排序

        public ChosenForwardState(int chosenCount, int samplesPerVert, float[] fullVals,
            int[] baseFillInt, int[] baseDefInt, long baseFillSum, long baseDefSum,
            float[] accBefore, byte[] sampleTouched, int[][] affectedVerts)
        {
            ChosenCount = chosenCount;
            SamplesPerVert = samplesPerVert;
            FullVals = fullVals;
            BaseFillInt = baseFillInt;
            BaseDefInt = baseDefInt;
            BaseFillSum = baseFillSum;
            BaseDefSum = baseDefSum;
            AccBefore = accBefore;
            SampleTouched = sampleTouched;
            AffectedVerts = affectedVerts;
        }
    }

    /// <summary>计算空间单点的护盾场强（0..1，平滑 smax 融合 + 三次 Hermite 平滑三次方，带精确代数截断与饱和早退）。</summary>
    public static float EvalPoint(float px, float py, float pz, SVec3[] genPositions, float invHalfR, float k)
    {
        if (k <= 0f || invHalfR <= 0f)
            return EvalPointRaw(px, py, pz, genPositions, invHalfR, k);
        float halfR = 1.0f / invHalfR;
        return EvalPointFrom(px, py, pz, genPositions, 0, 0f, invHalfR, halfR, k);
    }

    /// <summary>原始无剪枝逐塔融合（供 *BruteForce 基准调用，确保独立对照）。</summary>
    private static float EvalPointRaw(float px, float py, float pz, SVec3[] genPositions, float invHalfR, float k)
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
        return FinishField(acc);
    }

    /// <summary>
    /// 从给定初始累积量 <paramref name="initAcc"/> 与起始塔下标 <paramref name="startIdx"/> 续跑精确 smax，
    /// 利用精确代数截断（cur &lt;= acc - k 时 h==1 零贡献，免 Sqrt）与单调饱和早退（acc &gt;= 1 恒输出 1）。
    /// </summary>
    private static float EvalPointFrom(float px, float py, float pz,
        SVec3[] genPositions, int startIdx, float initAcc, float invHalfR, float halfR, float k)
    {
        float acc = initAcc;
        if (acc >= 1f) return 1f;

        float dCut = (acc <= k ? (1f + k - acc) : 1f) + CutoffMargin;
        float cutR = dCut * halfR;
        float cutoffSq = cutR * cutR;

        for (int i = startIdx; i < genPositions.Length; i++)
        {
            var g = genPositions[i];
            float dx = px - g.X;
            float dy = py - g.Y;
            float dz = pz - g.Z;
            float distSq = dx * dx + dy * dy + dz * dz;
            if (distSq >= cutoffSq) continue;

            float d = (float)Math.Sqrt(distSq) * invHalfR;
            float s = d > 1f ? 1f : d;
            float a = 1f - d * d;
            float b = 1f - d;
            float cur = a + s * (b - a);
            float h = 0.5f - 0.5f * (cur - acc) / k;
            if (h >= 1f) continue;

            if (h <= 0f)
                acc = cur;
            else
                acc = cur + h * (acc - cur) + k * h * (1f - h);

            // smax(a, b) = a + k*(1-h)^2 单调非减：一旦 acc >= 1，后续不可能低于 1，输出恒为 1f
            if (acc >= 1f) return 1f;

            // acc 增大后动态收紧精确免开方截断半径
            float newDCut = (acc <= k ? (1f + k - acc) : 1f) + CutoffMargin;
            float newCutR = newDCut * halfR;
            cutoffSq = newCutR * newCutR;
        }
        return FinishField(acc);
    }

    /// <summary>计算前 count 个塔（0..count-1）的原始累积量 acc（饱和时返回 1f，供增量追加与前缀检查点）。</summary>
    private static float EvalAccPrefix(float px, float py, float pz,
        SVec3[] genPositions, int count, float invHalfR, float halfR, float k)
    {
        float acc = 0f;
        float dCut = 1f + k + CutoffMargin;
        float cutR = dCut * halfR;
        float cutoffSq = cutR * cutR;

        for (int i = 0; i < count; i++)
        {
            var g = genPositions[i];
            float dx = px - g.X;
            float dy = py - g.Y;
            float dz = pz - g.Z;
            float distSq = dx * dx + dy * dy + dz * dz;
            if (distSq >= cutoffSq) continue;

            float d = (float)Math.Sqrt(distSq) * invHalfR;
            float s = d > 1f ? 1f : d;
            float a = 1f - d * d;
            float b = 1f - d;
            float cur = a + s * (b - a);
            float h = 0.5f - 0.5f * (cur - acc) / k;
            if (h >= 1f) continue;

            if (h <= 0f)
                acc = cur;
            else
                acc = cur + h * (acc - cur) + k * h * (1f - h);

            if (acc >= 1f) return 1f;

            float newDCut = (acc <= k ? (1f + k - acc) : 1f) + CutoffMargin;
            float newCutR = newDCut * halfR;
            cutoffSq = newCutR * newCutR;
        }
        return acc;
    }

    /// <summary>在已有 baseAcc 之后追加单座塔，返回新场强（无贡献时直接返回 baseVal，免 Sqrt/Hermite）。</summary>
    private static float EvalAppendSingle(float px, float py, float pz,
        float gx, float gy, float gz, float baseAcc, float baseVal, float baseCutSq,
        float invHalfR, float k)
    {
        if (baseAcc >= 1f) return 1f;
        float dx = px - gx;
        float dy = py - gy;
        float dz = pz - gz;
        float distSq = dx * dx + dy * dy + dz * dz;
        if (distSq >= baseCutSq) return baseVal;

        float d = (float)Math.Sqrt(distSq) * invHalfR;
        float s = d > 1f ? 1f : d;
        float a = 1f - d * d;
        float b = 1f - d;
        float cur = a + s * (b - a);
        float h = 0.5f - 0.5f * (cur - baseAcc) / k;
        if (h >= 1f) return baseVal;

        float acc = h <= 0f ? cur : cur + h * (baseAcc - cur) + k * h * (1f - h);
        return acc >= 1f ? 1f : FinishField(acc);
    }

    private static float FinishField(float acc)
    {
        float v = acc < 0f ? 0f : (acc > 1f ? 1f : acc);
        v = v * v * (3f - 2f * v);
        return v * v * v;
    }

    private static void ScoreFill(float vc, float v1, float v2, float v3, float v4,
        out int fillInt, out float fillF0)
    {
        float avg = 0.5f * vc + 0.125f * (v1 + v2 + v3 + v4);
        fillF0 = avg * 1.005f - 0.0025f;
        if (fillF0 < 0f) fillF0 = 0f;
        else if (fillF0 > 1f) fillF0 = 1f;
        fillInt = (int)(fillF0 * 1000f + 0.5f);
    }

    private static void ScoreDef(float vc, float planetRadius, out int defInt, out float defF)
    {
        float defLen = planetRadius + FieldAltitude * vc;
        if (defLen < planetRadius + 4.5f) defLen *= 0.96f;
        defF = (defLen - (planetRadius - 5.0f)) * 0.1f;
        if (defF < 0f) defF = 0f;
        else if (defF > 1f) defF = 1f;
        defInt = (int)(defF * 1000f + 0.5f);
    }

    /// <summary>评估单个物理网格顶点（Game Y-up 单位向量）的满盾填充整数分与防降落整数分（0..1000）。</summary>
    public static void EvaluateVertex(SVec3 n, SVec3[] genPositions, float planetRadius, float invHalfR, float k,
        out int fillInt, out int defInt, out float fillF0, out float defF)
    {
        ComputeTangentFrame(n, planetRadius, out float cx, out float cy, out float cz,
            out float t1x, out float t1y, out float t1z, out float t2x, out float t2y, out float t2z);

        float vc = EvalPoint(cx, cy, cz, genPositions, invHalfR, k);
        float v1 = EvalPoint(cx - TangentStep * t1x, cy - TangentStep * t1y, cz - TangentStep * t1z, genPositions, invHalfR, k);
        float v2 = EvalPoint(cx + TangentStep * t1x, cy + TangentStep * t1y, cz + TangentStep * t1z, genPositions, invHalfR, k);
        float v3 = EvalPoint(cx - TangentStep * t2x, cy - TangentStep * t2y, cz - TangentStep * t2z, genPositions, invHalfR, k);
        float v4 = EvalPoint(cx + TangentStep * t2x, cy + TangentStep * t2y, cz + TangentStep * t2z, genPositions, invHalfR, k);

        ScoreFill(vc, v1, v2, v3, v4, out fillInt, out fillF0);
        ScoreDef(vc, planetRadius, out defInt, out defF);
    }

    /// <summary>原始无剪枝单顶点评估（供 *BruteForce 基准调用）。</summary>
    private static void EvaluateVertexRaw(SVec3 n, SVec3[] genPositions, float planetRadius, float invHalfR, float k,
        out int fillInt, out int defInt, out float fillF0, out float defF)
    {
        ComputeTangentFrame(n, planetRadius, out float cx, out float cy, out float cz,
            out float t1x, out float t1y, out float t1z, out float t2x, out float t2y, out float t2z);

        float vc = EvalPointRaw(cx, cy, cz, genPositions, invHalfR, k);
        float v1 = EvalPointRaw(cx - TangentStep * t1x, cy - TangentStep * t1y, cz - TangentStep * t1z, genPositions, invHalfR, k);
        float v2 = EvalPointRaw(cx + TangentStep * t1x, cy + TangentStep * t1y, cz + TangentStep * t1z, genPositions, invHalfR, k);
        float v3 = EvalPointRaw(cx - TangentStep * t2x, cy - TangentStep * t2y, cz - TangentStep * t2z, genPositions, invHalfR, k);
        float v4 = EvalPointRaw(cx + TangentStep * t2x, cy + TangentStep * t2y, cz + TangentStep * t2z, genPositions, invHalfR, k);

        ScoreFill(vc, v1, v2, v3, v4, out fillInt, out fillF0);
        ScoreDef(vc, planetRadius, out defInt, out defF);
    }

    private static void ComputeTangentFrame(SVec3 n, float planetRadius,
        out float cx, out float cy, out float cz,
        out float t1x, out float t1y, out float t1z,
        out float t2x, out float t2y, out float t2z)
    {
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

        t2x = n.Y * t1z - n.Z * t1y;
        t2y = n.Z * t1x - n.X * t1z;
        t2z = n.X * t1y - n.Y * t1x;
        float l2 = (float)Math.Sqrt(t2x * t2x + t2y * t2y + t2z * t2z);
        if (l2 > 1e-8f)
        {
            float inv2 = 1f / l2;
            t2x *= inv2;
            t2y *= inv2;
            t2z *= inv2;
        }

        cx = n.X * planetRadius;
        cy = n.Y * planetRadius;
        cz = n.Z * planetRadius;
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

    private static SVec3[] BuildCombinedGens(SVec3[] initNorm, List<SVec3> chosenNorm, float genRadius)
    {
        int initCount = initNorm.Length;
        var arr = new SVec3[initCount + chosenNorm.Count];
        for (int i = 0; i < initCount; i++)
        {
            var d = initNorm[i];
            arr[i] = new SVec3(d.X * genRadius, d.Y * genRadius, d.Z * genRadius);
        }
        for (int i = 0; i < chosenNorm.Count; i++)
        {
            var d = chosenNorm[i];
            arr[initCount + i] = new SVec3(d.X * genRadius, d.Y * genRadius, d.Z * genRadius);
        }
        return arr;
    }

    private static SimReport EvaluateWithSamples(SVec3[] gens, MeshSamples mesh, float effK, CancellationToken ct)
    {
        var report = new SimReport();
        int vCount = mesh.VertexCount;
        if (vCount == 0) return report;

        long maxSum = (long)vCount * 1000L;
        report.MaxSum = maxSum;

        if (gens.Length == 0)
        {
            report.WorstFillIdx = 0;
            report.WorstFillVal = 0f;
            report.WorstDefIdx = 0;
            report.WorstDefVal = 0f;
            for (int i = 0; i < vCount; i++)
            {
                report.DeficientFillIndices.Add(i);
                report.DeficientDefIndices.Add(i);
            }
            return report;
        }

        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        var px = mesh.Px;
        var py = mesh.Py;
        var pz = mesh.Pz;

        long fillSum = 0;
        long defSum = 0;
        for (int i = 0; i < vCount; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            int b = i * 5;
            float vc = EvalPointFrom(px[b], py[b], pz[b], gens, 0, 0f, invHalfR, halfR, effK);
            float v1 = EvalPointFrom(px[b + 1], py[b + 1], pz[b + 1], gens, 0, 0f, invHalfR, halfR, effK);
            float v2 = EvalPointFrom(px[b + 2], py[b + 2], pz[b + 2], gens, 0, 0f, invHalfR, halfR, effK);
            float v3 = EvalPointFrom(px[b + 3], py[b + 3], pz[b + 3], gens, 0, 0f, invHalfR, halfR, effK);
            float v4 = EvalPointFrom(px[b + 4], py[b + 4], pz[b + 4], gens, 0, 0f, invHalfR, halfR, effK);

            ScoreFill(vc, v1, v2, v3, v4, out int fillInt, out float fillF0);
            ScoreDef(vc, planetRadius, out int defInt, out float defF);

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
    /// 完整评估全部网格顶点，输出精确的 FillRatio 与 DefenceRatio（预计算切平面采样 + 精确代数截断与饱和早退）。
    /// </summary>
    public static SimReport Evaluate(IReadOnlyList<SVec3> unitGameDirs, SVec3[] meshGameVerts,
        float planetRadius = 200f, float k = 2.1f, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (meshGameVerts.Length == 0) return new SimReport();

        float effK = k > 0.01f ? k : 2.1f;
        float genRadius = planetRadius + TowerOffset;
        var gens = ToGenPositions(unitGameDirs, genRadius);
        var mesh = new MeshSamples(meshGameVerts, planetRadius);
        return EvaluateWithSamples(gens, mesh, effK, ct);
    }

    /// <summary>
    /// 在 4 组真实全局排列（正序、倒序、两组固定种子 Fisher-Yates 洗牌）上评估顺序 <c>smax</c> 并返回最差报告。
    /// 复用已预计算的 <paramref name="mesh"/>，用于避免单一末尾追加顺序的乐观偏置。
    /// </summary>
    private static SimReport EvaluateMultiOrderWithSamples(SVec3[] gens, MeshSamples mesh,
        float effK, bool fullShield, CancellationToken ct)
    {
        SimReport worst = EvaluateWithSamples(gens, mesh, effK, ct);
        long worstKey = fullShield ? worst.FillSum : worst.DefSum;
        if (gens.Length <= 1) return worst;

        var buf = new SVec3[gens.Length];

        // 倒序（把末尾补洞塔放到最前，暴露末尾 smax 乐观偏置）
        for (int i = 0; i < gens.Length; i++) buf[i] = gens[gens.Length - 1 - i];
        var rev = EvaluateWithSamples(buf, mesh, effK, ct);
        long revKey = fullShield ? rev.FillSum : rev.DefSum;
        if (revKey < worstKey) { worst = rev; worstKey = revKey; }

        // 两组确定性 Fisher-Yates 洗牌（模拟无人机乱序建成）
        int[] seeds = { 101, 202 };
        for (int si = 0; si < seeds.Length; si++)
        {
            Array.Copy(gens, buf, gens.Length);
            var rnd = new Random(seeds[si]);
            for (int i = buf.Length - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                var tmp = buf[i];
                buf[i] = buf[j];
                buf[j] = tmp;
            }
            var sr = EvaluateWithSamples(buf, mesh, effK, ct);
            long sKey = fullShield ? sr.FillSum : sr.DefSum;
            if (sKey < worstKey) { worst = sr; worstKey = sKey; }
        }
        return worst;
    }

    /// <summary>
    /// 在 4 组真实全局建造序（正序、倒序、两组固定种子洗牌）上评估精确 Shader 仿真并返回最差报告。
    /// </summary>
    public static SimReport EvaluateMultiOrder(IReadOnlyList<SVec3> unitGameDirs, SVec3[] meshGameVerts,
        bool fullShield, float planetRadius = 200f, float k = 2.1f, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (meshGameVerts.Length == 0) return new SimReport();

        float effK = k > 0.01f ? k : 2.1f;
        float genRadius = planetRadius + TowerOffset;
        var gens = ToGenPositions(unitGameDirs, genRadius);
        var mesh = new MeshSamples(meshGameVerts, planetRadius);
        return EvaluateMultiOrderWithSamples(gens, mesh, effK, fullShield, ct);
    }

    /// <summary>
    /// 按每个采样点的最坏顺序（由近到远，cur 降序）评估顺序 <c>smax</c> 的精确下界。
    /// 因 <c>fieldGenerateShader</c> 顺序 <c>smax</c> 非结合且受无人机实际建造顺序影响，
    /// 若布局在 <see cref="EvaluateWorstOrder"/> 下达到 100%，则任意建造顺序在游戏内都保证 100%。
    /// </summary>
    public static SimReport EvaluateWorstOrder(IReadOnlyList<SVec3> unitGameDirs, SVec3[] meshGameVerts,
        float planetRadius = 200f, float k = 2.1f, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var report = new SimReport();
        int vCount = meshGameVerts.Length;
        if (vCount == 0) return report;

        long maxSum = (long)vCount * 1000L;
        report.MaxSum = maxSum;

        if (unitGameDirs.Count == 0)
        {
            report.WorstFillIdx = 0;
            report.WorstFillVal = 0f;
            report.WorstDefIdx = 0;
            report.WorstDefVal = 0f;
            for (int i = 0; i < vCount; i++)
            {
                report.DeficientFillIndices.Add(i);
                report.DeficientDefIndices.Add(i);
            }
            return report;
        }

        float effK = k > 0.01f ? k : 2.1f;
        float genRadius = planetRadius + TowerOffset;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        var gens = ToGenPositions(unitGameDirs, genRadius);
        var mesh = new MeshSamples(meshGameVerts, planetRadius);
        var activeDistSq = new float[gens.Length];
        var px = mesh.Px;
        var py = mesh.Py;
        var pz = mesh.Pz;

        long fillSum = 0;
        long defSum = 0;
        for (int i = 0; i < vCount; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            int b = i * 5;
            float vc = EvalPointWorstOrder(px[b], py[b], pz[b], gens, invHalfR, halfR, effK, activeDistSq);
            float v1 = EvalPointWorstOrder(px[b + 1], py[b + 1], pz[b + 1], gens, invHalfR, halfR, effK, activeDistSq);
            float v2 = EvalPointWorstOrder(px[b + 2], py[b + 2], pz[b + 2], gens, invHalfR, halfR, effK, activeDistSq);
            float v3 = EvalPointWorstOrder(px[b + 3], py[b + 3], pz[b + 3], gens, invHalfR, halfR, effK, activeDistSq);
            float v4 = EvalPointWorstOrder(px[b + 4], py[b + 4], pz[b + 4], gens, invHalfR, halfR, effK, activeDistSq);

            ScoreFill(vc, v1, v2, v3, v4, out int fillInt, out float fillF0);
            ScoreDef(vc, planetRadius, out int defInt, out float defF);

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

    /// <summary>单点最坏建造序求值：把截断半径内的塔按 distSq 升序插入排序（cur 降序）后顺序 smax。</summary>
    private static float EvalPointWorstOrder(float px, float py, float pz,
        SVec3[] genPositions, float invHalfR, float halfR, float k, float[] activeDistSq)
    {
        float initDCut = 1f + k + CutoffMargin;
        float initCutR = initDCut * halfR;
        float initCutoffSq = initCutR * initCutR;

        int count = 0;
        for (int i = 0; i < genPositions.Length; i++)
        {
            var g = genPositions[i];
            float dx = px - g.X;
            float dy = py - g.Y;
            float dz = pz - g.Z;
            float distSq = dx * dx + dy * dy + dz * dz;
            if (distSq >= initCutoffSq) continue;

            // 插入排序（升序）：单点有效塔数极少，零分配且确定性
            int pos = count;
            while (pos > 0 && activeDistSq[pos - 1] > distSq)
            {
                activeDistSq[pos] = activeDistSq[pos - 1];
                pos--;
            }
            activeDistSq[pos] = distSq;
            count++;
        }

        float acc = 0f;
        float cutoffSq = initCutoffSq;
        for (int a = 0; a < count; a++)
        {
            float distSq = activeDistSq[a];
            if (distSq >= cutoffSq) break;

            float d = (float)Math.Sqrt(distSq) * invHalfR;
            float s = d > 1f ? 1f : d;
            float va = 1f - d * d;
            float vb = 1f - d;
            float cur = va + s * (vb - va);
            float h = 0.5f - 0.5f * (cur - acc) / k;
            if (h >= 1f) break;

            if (h <= 0f)
                acc = cur;
            else
                acc = cur + h * (acc - cur) + k * h * (1f - h);

            if (acc >= 1f) return 1f;

            float newDCut = (acc <= k ? (1f + k - acc) : 1f) + CutoffMargin;
            float newCutR = newDCut * halfR;
            cutoffSq = newCutR * newCutR;
        }
        return FinishField(acc);
    }

    /// <summary>
    /// 在求解器基础选点（chosenGameDirs）之上，用精确 shader 仿真执行：
    /// 阶段 A（增量缓存 baseAcc 补洞）→ 阶段 B（前缀检查点精确剪枝）→ 阶段 C（Shader 精确 Ruin-and-Recreate LNS 局部减盾）。
    /// 绝不删除或移动已有盾（initialGameDirs）。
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
        ct.ThrowIfCancellationRequested();

        var chosen = new List<SVec3>(chosenGameDirs.Count);
        for (int i = 0; i < chosenGameDirs.Count; i++)
            chosen.Add(SVec3.Normalize(chosenGameDirs[i]));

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
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        float cos3Deg = (float)Math.Cos(3.0 * Math.PI / 180.0);

        var initNorm = new SVec3[initialGameDirs.Length];
        for (int i = 0; i < initialGameDirs.Length; i++)
            initNorm[i] = SVec3.Normalize(initialGameDirs[i]);

        var mesh = new MeshSamples(meshGameVerts, planetRadius);
        SphereBucketIndex? candBucket = candGameDirs.Length > 0 ? new SphereBucketIndex(candGameDirs, 16) : null;

        int addedCount = 0;
        var nearBuf = new List<int>(256);

        // ---- 阶段 A：精确 shader 增量补洞（缓存缺口顶点 baseAcc，每候选仅追加 1 步 smax）----
        for (int step = 0; step < maxPatch && candBucket != null; step++)
        {
            ct.ThrowIfCancellationRequested();
            var baseGens = BuildCombinedGens(initNorm, chosen, genRadius);
            var report = EvaluateWithSamples(baseGens, mesh, effK, ct);
            bool reached = fullShield ? (report.FillSum >= report.MaxSum) : (report.DefSum >= report.MaxSum);
            if (reached) break;

            var deficient = fullShield ? report.DeficientFillIndices : report.DeficientDefIndices;
            int worstIdx = fullShield ? report.WorstFillIdx : report.WorstDefIdx;
            if (worstIdx < 0 || deficient.Count == 0) break;

            var worstVert = meshGameVerts[worstIdx];
            nearBuf.Clear();
            candBucket.QueryInto(worstVert, 42.0, nearBuf);
            if (nearBuf.Count == 0) break;

            var valid = new List<(float dist2, int origIdx, SVec3 dir)>(nearBuf.Count);
            for (int ni = 0; ni < nearBuf.Count; ni++)
            {
                int ci = nearBuf[ni];
                var c = candGameDirs[ci];
                if (IsTooClose(c, initNorm, chosen, -1, cos3Deg)) continue;
                valid.Add((SVec3.DistanceSquared(c, worstVert), ci, c));
            }
            if (valid.Count == 0) break;

            valid.Sort((a, b) =>
            {
                int cmp = a.dist2.CompareTo(b.dist2);
                return cmp != 0 ? cmp : a.origIdx.CompareTo(b.origIdx);
            });

            // 选取最多 112 个代表候选：前 48 个最近点 + 后续均匀跨度 64 个点
            var sampleCands = new List<SVec3>(112);
            int firstTake = Math.Min(48, valid.Count);
            for (int i = 0; i < firstTake; i++) sampleCands.Add(valid[i].dir);
            if (valid.Count > firstTake)
            {
                int rem = valid.Count - firstTake;
                int extraTake = Math.Min(64, rem);
                for (int i = 0; i < extraTake; i++)
                {
                    int idx = firstTake + (int)((long)i * rem / extraTake);
                    sampleCands.Add(valid[idx].dir);
                }
            }

            // 预计算缺口顶点子集的精确 baseAcc / baseVal / baseCutSq
            int dCount = deficient.Count;
            int spv = fullShield ? 5 : 1;
            int totalSamples = dCount * spv;
            var baseAcc = new float[totalSamples];
            var baseVal = new float[totalSamples];
            var baseCutSq = new float[totalSamples];
            var defPx = new float[totalSamples];
            var defPy = new float[totalSamples];
            var defPz = new float[totalSamples];

            long baseSubSum = 0;
            double baseFloatSum = 0.0;
            for (int d = 0; d < dCount; d++)
            {
                int vi = deficient[d];
                int mb = vi * 5;
                int db = d * spv;
                for (int s = 0; s < spv; s++)
                {
                    float px = mesh.Px[mb + s];
                    float py = mesh.Py[mb + s];
                    float pz = mesh.Pz[mb + s];
                    defPx[db + s] = px;
                    defPy[db + s] = py;
                    defPz[db + s] = pz;

                    float acc = EvalAccPrefix(px, py, pz, baseGens, baseGens.Length, invHalfR, halfR, effK);
                    baseAcc[db + s] = acc;
                    baseVal[db + s] = acc >= 1f ? 1f : FinishField(acc);
                    if (acc < 1f)
                    {
                        float dCut = (acc <= effK ? (1f + effK - acc) : 1f) + CutoffMargin;
                        float cutR = dCut * halfR;
                        baseCutSq[db + s] = cutR * cutR;
                    }
                }

                if (fullShield)
                {
                    ScoreFill(baseVal[db], baseVal[db + 1], baseVal[db + 2], baseVal[db + 3], baseVal[db + 4],
                        out int fi, out float ff);
                    baseSubSum += fi;
                    baseFloatSum += ff;
                }
                else
                {
                    ScoreDef(baseVal[db], planetRadius, out int di, out float df);
                    baseSubSum += di;
                    baseFloatSum += df;
                }
            }

            SVec3? bestCand = null;
            long bestSubSum = baseSubSum;
            double bestFloatSum = baseFloatSum;

            for (int ci = 0; ci < sampleCands.Count; ci++)
            {
                ct.ThrowIfCancellationRequested();
                var cn = SVec3.Normalize(sampleCands[ci]);
                float gx = cn.X * genRadius;
                float gy = cn.Y * genRadius;
                float gz = cn.Z * genRadius;

                long subSum = 0;
                double floatSum = 0.0;
                if (fullShield)
                {
                    for (int d = 0; d < dCount; d++)
                    {
                        int db = d * 5;
                        float v0 = EvalAppendSingle(defPx[db], defPy[db], defPz[db], gx, gy, gz,
                            baseAcc[db], baseVal[db], baseCutSq[db], invHalfR, effK);
                        float v1 = EvalAppendSingle(defPx[db + 1], defPy[db + 1], defPz[db + 1], gx, gy, gz,
                            baseAcc[db + 1], baseVal[db + 1], baseCutSq[db + 1], invHalfR, effK);
                        float v2 = EvalAppendSingle(defPx[db + 2], defPy[db + 2], defPz[db + 2], gx, gy, gz,
                            baseAcc[db + 2], baseVal[db + 2], baseCutSq[db + 2], invHalfR, effK);
                        float v3 = EvalAppendSingle(defPx[db + 3], defPy[db + 3], defPz[db + 3], gx, gy, gz,
                            baseAcc[db + 3], baseVal[db + 3], baseCutSq[db + 3], invHalfR, effK);
                        float v4 = EvalAppendSingle(defPx[db + 4], defPy[db + 4], defPz[db + 4], gx, gy, gz,
                            baseAcc[db + 4], baseVal[db + 4], baseCutSq[db + 4], invHalfR, effK);

                        ScoreFill(v0, v1, v2, v3, v4, out int fi, out float ff);
                        subSum += fi;
                        floatSum += ff;
                    }
                }
                else
                {
                    for (int d = 0; d < dCount; d++)
                    {
                        float v0 = EvalAppendSingle(defPx[d], defPy[d], defPz[d], gx, gy, gz,
                            baseAcc[d], baseVal[d], baseCutSq[d], invHalfR, effK);
                        ScoreDef(v0, planetRadius, out int di, out float df);
                        subSum += di;
                        floatSum += df;
                    }
                }

                if (subSum > bestSubSum || (subSum == bestSubSum && floatSum > bestFloatSum + 1e-4))
                {
                    bestSubSum = subSum;
                    bestFloatSum = floatSum;
                    bestCand = cn;
                }
            }

            if (!bestCand.HasValue || (bestSubSum <= baseSubSum && bestFloatSum <= baseFloatSum + 1e-4))
                break;

            chosen.Add(bestCand.Value);
            addedCount++;
        }

        // ---- 阶段 A.2：多建造序稳健性补洞（仅满盾模式）----
        // 避免末尾追加偏置造成“正序 100%、换顺序掉 99.85%”；将新候选置于 index 0 打分。
        if (fullShield && candBucket != null && addedCount < maxPatch)
        {
            var multiRep = EvaluateMultiOrderWithSamples(BuildCombinedGens(initNorm, chosen, genRadius), mesh, effK, true, ct);
            int maxExtra = Math.Min(2, maxPatch - addedCount);
            for (int extra = 0; extra < maxExtra && multiRep.FillRatio < MultiOrderFullTargetRatio; extra++)
            {
                ct.ThrowIfCancellationRequested();
                var deficient = multiRep.DeficientFillIndices;
                int worstIdx = multiRep.WorstFillIdx;
                if (worstIdx < 0 || deficient.Count == 0) break;

                var worstVert = meshGameVerts[worstIdx];
                nearBuf.Clear();
                candBucket.QueryInto(worstVert, 42.0, nearBuf);
                if (nearBuf.Count == 0) break;

                var valid = new List<(float dist2, int origIdx, SVec3 dir)>(nearBuf.Count);
                for (int ni = 0; ni < nearBuf.Count; ni++)
                {
                    int ci = nearBuf[ni];
                    var c = candGameDirs[ci];
                    if (IsTooClose(c, initNorm, chosen, -1, cos3Deg)) continue;
                    valid.Add((SVec3.DistanceSquared(c, worstVert), ci, c));
                }
                if (valid.Count == 0) break;

                valid.Sort((a, b) =>
                {
                    int cmp = a.dist2.CompareTo(b.dist2);
                    return cmp != 0 ? cmp : a.origIdx.CompareTo(b.origIdx);
                });

                var sampleCands = new List<SVec3>(64);
                int firstTake = Math.Min(32, valid.Count);
                for (int i = 0; i < firstTake; i++) sampleCands.Add(valid[i].dir);
                if (valid.Count > firstTake)
                {
                    int rem = valid.Count - firstTake;
                    int extraTake = Math.Min(32, rem);
                    for (int i = 0; i < extraTake; i++)
                    {
                        int idx = firstTake + (int)((long)i * rem / extraTake);
                        sampleCands.Add(valid[idx].dir);
                    }
                }

                var defVerts = new SVec3[deficient.Count];
                for (int i = 0; i < deficient.Count; i++) defVerts[i] = meshGameVerts[deficient[i]];
                var defMesh = new MeshSamples(defVerts, planetRadius);

                var baseGens = BuildCombinedGens(initNorm, chosen, genRadius);
                var baseSub = EvaluateWithSamples(baseGens, defMesh, effK, ct);
                long bestSubSum = baseSub.FillSum;
                float bestWorst = baseSub.WorstFillVal;
                SVec3? bestCand = null;

                var trialGens = new SVec3[baseGens.Length + 1];
                Array.Copy(baseGens, 0, trialGens, 1, baseGens.Length);

                for (int ci = 0; ci < sampleCands.Count; ci++)
                {
                    ct.ThrowIfCancellationRequested();
                    var cn = SVec3.Normalize(sampleCands[ci]);
                    trialGens[0] = new SVec3(cn.X * genRadius, cn.Y * genRadius, cn.Z * genRadius);
                    var tSub = EvaluateWithSamples(trialGens, defMesh, effK, ct);
                    if (tSub.FillSum > bestSubSum || (tSub.FillSum == bestSubSum && tSub.WorstFillVal > bestWorst + 1e-4f))
                    {
                        bestSubSum = tSub.FillSum;
                        bestWorst = tSub.WorstFillVal;
                        bestCand = cn;
                    }
                }

                if (!bestCand.HasValue || (bestSubSum <= baseSub.FillSum && bestWorst <= baseSub.WorstFillVal + 1e-4f))
                    break;

                chosen.Add(bestCand.Value);
                addedCount++;
                multiRep = EvaluateMultiOrderWithSamples(BuildCombinedGens(initNorm, chosen, genRadius), mesh, effK, true, ct);
            }
        }

        // ---- 阶段 B：精确 shader 前缀检查点剪枝（绝不删除已有盾，只检查新盾）----
        var baseAfterPatch = EvaluateWithSamples(BuildCombinedGens(initNorm, chosen, genRadius), mesh, effK, ct);
        long targetFillSum = baseAfterPatch.FillSum;
        long targetDefSum = baseAfterPatch.DefSum;
        int prunedCount = 0;

        var stateAfterPrune = RunExactPrune(chosen, initNorm, mesh, meshGameVerts, fullShield,
            genRadius, effK, targetFillSum, targetDefSum, ref prunedCount, ct);

        // ---- 阶段 C：Shader 精确 Ruin-and-Recreate LNS（删 1 新盾 + 邻近 <=3 新盾局部坐标下降）----
        if (candBucket != null && chosen.Count >= 2)
        {
            RunShaderLns(chosen, initNorm, candGameDirs, candBucket, mesh, meshGameVerts,
                fullShield, genRadius, effK, cos3Deg, targetFillSum, targetDefSum,
                stateAfterPrune, nearBuf, ref prunedCount, ct);
        }

        var finalReport = EvaluateWithSamples(BuildCombinedGens(initNorm, chosen, genRadius), mesh, effK, ct);
        return new RefineResult
        {
            Dirs = chosen,
            FinalReport = finalReport,
            AddedCount = addedCount,
            PrunedCount = prunedCount,
        };
    }

    private static bool IsTooClose(SVec3 c, SVec3[] initNorm, List<SVec3> chosen, int skipChosenIdx, float cos3Deg)
    {
        for (int i = 0; i < initNorm.Length; i++)
        {
            if (SVec3.Dot(c, initNorm[i]) > cos3Deg) return true;
        }
        for (int i = 0; i < chosen.Count; i++)
        {
            if (i == skipChosenIdx) continue;
            if (SVec3.Dot(c, chosen[i]) > cos3Deg) return true;
        }
        return false;
    }

    /// <summary>单遍前向扫描：记录每座新盾的前缀 accBefore、是否触发 h &lt; 1 以及受影响顶点（由近到远排序）。</summary>
    private static ChosenForwardState BuildChosenForwardState(
        SVec3[] gens, int initCount, MeshSamples mesh, SVec3[] meshGameVerts,
        List<SVec3> chosen, float effK, bool fullShield, CancellationToken ct)
    {
        int vCount = mesh.VertexCount;
        int cCount = chosen.Count;
        int totalGens = gens.Length;
        int spv = fullShield ? 5 : 1;
        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;

        var fullVals = new float[vCount * spv];
        var baseFillInt = new int[vCount];
        var baseDefInt = new int[vCount];
        var accBefore = new float[vCount * spv * cCount];
        var sampleTouched = new byte[vCount * spv * cCount];
        var affLists = new List<int>[cCount];
        for (int c = 0; c < cCount; c++) affLists[c] = new List<int>(256);

        var vertStamp = new int[cCount];
        for (int c = 0; c < cCount; c++) vertStamp[c] = -1;

        var pxArr = mesh.Px;
        var pyArr = mesh.Py;
        var pzArr = mesh.Pz;
        float initDCut = 1f + effK + CutoffMargin;
        float initCutR = initDCut * halfR;
        float initCutoffSq = initCutR * initCutR;

        long baseFillSum = 0;
        long baseDefSum = 0;

        for (int v = 0; v < vCount; v++)
        {
            if ((v & 255) == 0) ct.ThrowIfCancellationRequested();
            int vBase = v * 5;
            int fBase = v * spv;

            for (int s = 0; s < spv; s++)
            {
                float px = pxArr[vBase + s];
                float py = pyArr[vBase + s];
                float pz = pzArr[vBase + s];

                float acc = 0f;
                float cutoffSq = initCutoffSq;
                int slotBase = (fBase + s) * cCount;
                bool saturated = false;

                for (int gi = 0; gi < totalGens; gi++)
                {
                    var g = gens[gi];
                    float dx = px - g.X;
                    float dy = py - g.Y;
                    float dz = pz - g.Z;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq >= cutoffSq) continue;

                    float d = (float)Math.Sqrt(distSq) * invHalfR;
                    float sv = d > 1f ? 1f : d;
                    float a = 1f - d * d;
                    float b = 1f - d;
                    float cur = a + sv * (b - a);
                    float h = 0.5f - 0.5f * (cur - acc) / effK;
                    if (h >= 1f) continue;

                    if (gi >= initCount)
                    {
                        int c = gi - initCount;
                        accBefore[slotBase + c] = acc;
                        sampleTouched[slotBase + c] = 1;
                        if (vertStamp[c] != v)
                        {
                            vertStamp[c] = v;
                            affLists[c].Add(v);
                        }
                    }

                    if (h <= 0f)
                        acc = cur;
                    else
                        acc = cur + h * (acc - cur) + effK * h * (1f - h);

                    if (acc >= 1f)
                    {
                        saturated = true;
                        break;
                    }

                    float newDCut = (acc <= effK ? (1f + effK - acc) : 1f) + CutoffMargin;
                    float newCutR = newDCut * halfR;
                    cutoffSq = newCutR * newCutR;
                }

                fullVals[fBase + s] = saturated ? 1f : FinishField(acc);
            }

            if (fullShield)
            {
                ScoreFill(fullVals[fBase], fullVals[fBase + 1], fullVals[fBase + 2], fullVals[fBase + 3], fullVals[fBase + 4],
                    out int fi, out _);
                baseFillInt[v] = fi;
                baseFillSum += fi;
            }
            ScoreDef(fullVals[fBase], planetRadius, out int di, out _);
            baseDefInt[v] = di;
            baseDefSum += di;
        }

        // 受影响顶点按距对应新盾由近到远排序，使阶段 B 剪枝能在前几个点立刻早退
        var affectedVerts = new int[cCount][];
        for (int c = 0; c < cCount; c++)
        {
            var list = affLists[c];
            int len = list.Count;
            var arr = new int[len];
            var keys = new float[len];
            var dir = chosen[c];
            for (int k = 0; k < len; k++)
            {
                int vi = list[k];
                arr[k] = vi;
                keys[k] = SVec3.DistanceSquared(meshGameVerts[vi], dir);
            }
            Array.Sort(keys, arr);
            affectedVerts[c] = arr;
        }

        return new ChosenForwardState(cCount, spv, fullVals, baseFillInt, baseDefInt,
            baseFillSum, baseDefSum, accBefore, sampleTouched, affectedVerts);
    }

    /// <summary>阶段 B：利用前缀检查点与单调早退执行精确倒序冗余剪枝，返回最终完整前向状态供阶段 C 复用。</summary>
    private static ChosenForwardState? RunExactPrune(
        List<SVec3> chosen, SVec3[] initNorm, MeshSamples mesh, SVec3[] meshGameVerts,
        bool fullShield, float genRadius, float effK,
        long targetFillSum, long targetDefSum, ref int prunedCount, CancellationToken ct)
    {
        if (chosen.Count == 0) return null;

        int initCount = initNorm.Length;
        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        long maxSum = (long)mesh.VertexCount * 1000L;
        var pxArr = mesh.Px;
        var pyArr = mesh.Py;
        var pzArr = mesh.Pz;

        ChosenForwardState? lastCleanState = null;
        bool removedAny = true;
        while (removedAny && chosen.Count > 0)
        {
            removedAny = false;
            var gens = BuildCombinedGens(initNorm, chosen, genRadius);
            var state = BuildChosenForwardState(gens, initCount, mesh, meshGameVerts, chosen, effK, fullShield, ct);

            for (int c = chosen.Count - 1; c >= 0; c--)
            {
                ct.ThrowIfCancellationRequested();

                bool ok;
                if (gens.Length == 1)
                {
                    // 仅剩最后 1 座塔且无已有盾：删除后为 0 盾（总分 0）
                    ok = fullShield
                        ? (0 >= targetFillSum && 0 >= targetDefSum)
                        : (0 >= targetDefSum);
                }
                else
                {
                    int cCount = state.ChosenCount;
                    int spv = state.SamplesPerVert;
                    long fillSlack = state.BaseFillSum - targetFillSum;
                    long defSlack = state.BaseDefSum - targetDefSum;
                    long fillAbortLimit = (fullShield && targetFillSum == maxSum) ? 0 : fillSlack + 16;
                    long defAbortLimit = (targetDefSum == maxSum) ? 0 : defSlack + 16;

                    long totalFillDrop = 0;
                    long totalDefDrop = 0;
                    ok = true;
                    int[] aff = state.AffectedVerts[c];
                    int startJ = initCount + c + 1;

                    for (int k = 0; k < aff.Length; k++)
                    {
                        int v = aff[k];
                        int vBase = v * 5;
                        int fBase = v * spv;

                        if (fullShield)
                        {
                            int s0 = (fBase + 0) * cCount + c;
                            int s1 = (fBase + 1) * cCount + c;
                            int s2 = (fBase + 2) * cCount + c;
                            int s3 = (fBase + 3) * cCount + c;
                            int s4 = (fBase + 4) * cCount + c;

                            float v0 = state.SampleTouched[s0] != 0
                                ? EvalPointFrom(pxArr[vBase], pyArr[vBase], pzArr[vBase], gens, startJ, state.AccBefore[s0], invHalfR, halfR, effK)
                                : state.FullVals[fBase];
                            float v1 = state.SampleTouched[s1] != 0
                                ? EvalPointFrom(pxArr[vBase + 1], pyArr[vBase + 1], pzArr[vBase + 1], gens, startJ, state.AccBefore[s1], invHalfR, halfR, effK)
                                : state.FullVals[fBase + 1];
                            float v2 = state.SampleTouched[s2] != 0
                                ? EvalPointFrom(pxArr[vBase + 2], pyArr[vBase + 2], pzArr[vBase + 2], gens, startJ, state.AccBefore[s2], invHalfR, halfR, effK)
                                : state.FullVals[fBase + 2];
                            float v3 = state.SampleTouched[s3] != 0
                                ? EvalPointFrom(pxArr[vBase + 3], pyArr[vBase + 3], pzArr[vBase + 3], gens, startJ, state.AccBefore[s3], invHalfR, halfR, effK)
                                : state.FullVals[fBase + 3];
                            float v4 = state.SampleTouched[s4] != 0
                                ? EvalPointFrom(pxArr[vBase + 4], pyArr[vBase + 4], pzArr[vBase + 4], gens, startJ, state.AccBefore[s4], invHalfR, halfR, effK)
                                : state.FullVals[fBase + 4];

                            ScoreFill(v0, v1, v2, v3, v4, out int fi, out _);
                            ScoreDef(v0, planetRadius, out int di, out _);
                            totalFillDrop += (state.BaseFillInt[v] - fi);
                            totalDefDrop += (state.BaseDefInt[v] - di);
                            if (totalFillDrop > fillAbortLimit || totalDefDrop > defAbortLimit)
                            {
                                ok = false;
                                break;
                            }
                        }
                        else
                        {
                            int s0 = fBase * cCount + c;
                            float v0 = state.SampleTouched[s0] != 0
                                ? EvalPointFrom(pxArr[vBase], pyArr[vBase], pzArr[vBase], gens, startJ, state.AccBefore[s0], invHalfR, halfR, effK)
                                : state.FullVals[fBase];
                            ScoreDef(v0, planetRadius, out int di, out _);
                            totalDefDrop += (state.BaseDefInt[v] - di);
                            if (totalDefDrop > defAbortLimit)
                            {
                                ok = false;
                                break;
                            }
                        }
                    }

                    if (ok)
                    {
                        ok = fullShield
                            ? (state.BaseFillSum - totalFillDrop >= targetFillSum && state.BaseDefSum - totalDefDrop >= targetDefSum)
                            : (state.BaseDefSum - totalDefDrop >= targetDefSum);
                    }
                }

                if (ok)
                {
                    chosen.RemoveAt(c);
                    prunedCount++;
                    removedAny = true;
                    if (chosen.Count == 0) break;
                    // 若本趟还需继续向前扫描 c-1..0，重建前向状态确保未受影响样本值 100% 最新
                    if (c > 0)
                    {
                        gens = BuildCombinedGens(initNorm, chosen, genRadius);
                        state = BuildChosenForwardState(gens, initCount, mesh, meshGameVerts, chosen, effK, fullShield, ct);
                    }
                }
            }

            if (!removedAny)
                lastCleanState = state;
        }

        return lastCleanState;
    }

    /// <summary>
    /// 阶段 C：Shader 精确 Ruin-and-Recreate LNS。
    /// 尝试移除造成小缺口（&lt;=250 顶点）的新盾，仅移动邻近 &lt;=3 座新盾做 &lt;=2 轮精确坐标下降；
    /// 仅当全局精确评估完全恢复目标分（严格减 1 盾零退化）时接受，否则完整回滚。
    /// </summary>
    private static void RunShaderLns(
        List<SVec3> chosen, SVec3[] initNorm, SVec3[] candGameDirs, SphereBucketIndex candBucket,
        MeshSamples mesh, SVec3[] meshGameVerts, bool fullShield,
        float genRadius, float effK, float cos3Deg,
        long targetFillSum, long targetDefSum,
        ChosenForwardState? initialState, List<int> nearBuf, ref int prunedCount, CancellationToken ct)
    {
        int vCount = mesh.VertexCount;
        int initCount = initNorm.Length;
        int spv = fullShield ? 5 : 1;
        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        long maxSum = (long)vCount * 1000L;

        double neighborRadiusDeg = fullShield ? 85.0 : 115.0;
        float neighborChord = SphereMath.ChordOf(neighborRadiusDeg);
        float neighborChordSq = neighborChord * neighborChord;
        double moveRadiusDeg = fullShield ? 18.0 : 24.0;

        // 阶段 C 复用缓冲区（避免循环内重复分配）
        var prefixAcc = new float[vCount * spv];
        var prefixCutSq = new float[vCount * spv];
        var withoutVals = new float[vCount * spv];
        var activeVertsBuf = new int[vCount];
        var activeWeightBuf = new int[vCount];

        ChosenForwardState? state = initialState;

        for (int dropRound = 0; dropRound < MaxSuccessfulDrops && chosen.Count >= 2; dropRound++)
        {
            ct.ThrowIfCancellationRequested();
            var gens = BuildCombinedGens(initNorm, chosen, genRadius);
            state ??= BuildChosenForwardState(gens, initCount, mesh, meshGameVerts, chosen, effK, fullShield, ct);

            // 统计基础已有缺口顶点数（通常为 0；若因永久障碍存在大缺口则跳过 LNS）
            int baseDefCount = 0;
            for (int v = 0; v < vCount; v++)
            {
                bool def = fullShield
                    ? (state.BaseFillInt[v] < 1000 || state.BaseDefInt[v] < 1000)
                    : (state.BaseDefInt[v] < 1000);
                if (def) baseDefCount++;
            }
            if (baseDefCount > MaxRuinDeficit) break;

            // 找出删除后缺口 <= MaxRuinDeficit 的新盾候选，按总跌落升序排列
            var dropCands = new List<(long dropScore, int defCount, int chosenIdx, SVec3 holeCenter)>(chosen.Count);
            int cCount = state.ChosenCount;
            var pxArr = mesh.Px;
            var pyArr = mesh.Py;
            var pzArr = mesh.Pz;

            for (int c = 0; c < cCount; c++)
            {
                ct.ThrowIfCancellationRequested();
                int[] aff = state.AffectedVerts[c];
                int startJ = initCount + c + 1;

                int totalDefCount = baseDefCount;
                long dropScore = 0;
                double hx = 0.0, hy = 0.0, hz = 0.0;
                int holeVerts = 0;
                bool tooLarge = false;

                for (int k = 0; k < aff.Length; k++)
                {
                    int v = aff[k];
                    int vBase = v * 5;
                    int fBase = v * spv;
                    bool wasDef = fullShield
                        ? (state.BaseFillInt[v] < 1000 || state.BaseDefInt[v] < 1000)
                        : (state.BaseDefInt[v] < 1000);

                    int fi = 1000;
                    int di;
                    if (fullShield)
                    {
                        int s0 = (fBase + 0) * cCount + c;
                        int s1 = (fBase + 1) * cCount + c;
                        int s2 = (fBase + 2) * cCount + c;
                        int s3 = (fBase + 3) * cCount + c;
                        int s4 = (fBase + 4) * cCount + c;

                        float v0 = state.SampleTouched[s0] != 0
                            ? EvalPointFrom(pxArr[vBase], pyArr[vBase], pzArr[vBase], gens, startJ, state.AccBefore[s0], invHalfR, halfR, effK)
                            : state.FullVals[fBase];
                        float v1 = state.SampleTouched[s1] != 0
                            ? EvalPointFrom(pxArr[vBase + 1], pyArr[vBase + 1], pzArr[vBase + 1], gens, startJ, state.AccBefore[s1], invHalfR, halfR, effK)
                            : state.FullVals[fBase + 1];
                        float v2 = state.SampleTouched[s2] != 0
                            ? EvalPointFrom(pxArr[vBase + 2], pyArr[vBase + 2], pzArr[vBase + 2], gens, startJ, state.AccBefore[s2], invHalfR, halfR, effK)
                            : state.FullVals[fBase + 2];
                        float v3 = state.SampleTouched[s3] != 0
                            ? EvalPointFrom(pxArr[vBase + 3], pyArr[vBase + 3], pzArr[vBase + 3], gens, startJ, state.AccBefore[s3], invHalfR, halfR, effK)
                            : state.FullVals[fBase + 3];
                        float v4 = state.SampleTouched[s4] != 0
                            ? EvalPointFrom(pxArr[vBase + 4], pyArr[vBase + 4], pzArr[vBase + 4], gens, startJ, state.AccBefore[s4], invHalfR, halfR, effK)
                            : state.FullVals[fBase + 4];

                        ScoreFill(v0, v1, v2, v3, v4, out fi, out _);
                        ScoreDef(v0, planetRadius, out di, out _);
                        int fd = state.BaseFillInt[v] - fi;
                        int dd = state.BaseDefInt[v] - di;
                        if (fd > 0) dropScore += fd;
                        if (dd > 0) dropScore += dd;
                    }
                    else
                    {
                        int s0 = fBase * cCount + c;
                        float v0 = state.SampleTouched[s0] != 0
                            ? EvalPointFrom(pxArr[vBase], pyArr[vBase], pzArr[vBase], gens, startJ, state.AccBefore[s0], invHalfR, halfR, effK)
                            : state.FullVals[fBase];
                        ScoreDef(v0, planetRadius, out di, out _);
                        int dd = state.BaseDefInt[v] - di;
                        if (dd > 0) dropScore += dd;
                    }

                    bool nowDef = fullShield ? (fi < 1000 || di < 1000) : (di < 1000);
                    if (nowDef && !wasDef)
                    {
                        totalDefCount++;
                        if (totalDefCount > MaxRuinDeficit)
                        {
                            tooLarge = true;
                            break;
                        }
                        var mv = meshGameVerts[v];
                        hx += mv.X;
                        hy += mv.Y;
                        hz += mv.Z;
                        holeVerts++;
                    }
                }

                if (!tooLarge && dropScore > 0)
                {
                    SVec3 holeCenter = chosen[c];
                    if (holeVerts > 0)
                    {
                        double len2 = hx * hx + hy * hy + hz * hz;
                        if (len2 > 1e-8)
                        {
                            float invLen = (float)(1.0 / Math.Sqrt(len2));
                            holeCenter = new SVec3((float)hx * invLen, (float)hy * invLen, (float)hz * invLen);
                        }
                    }
                    dropCands.Add((dropScore, totalDefCount, c, holeCenter));
                }
            }

            if (dropCands.Count == 0) break;

            dropCands.Sort((a, b) =>
            {
                int cmp = a.dropScore.CompareTo(b.dropScore);
                if (cmp != 0) return cmp;
                cmp = a.defCount.CompareTo(b.defCount);
                if (cmp != 0) return cmp;
                return b.chosenIdx.CompareTo(a.chosenIdx);
            });

            bool reduced = false;
            int maxTries = Math.Min(MaxDropTriesPerPass, dropCands.Count);

            for (int ti = 0; ti < maxTries; ti++)
            {
                ct.ThrowIfCancellationRequested();
                var dc = dropCands[ti];

                // 构造移除 dc.chosenIdx 后的工作副本（失败则完整抛弃回滚）
                var workChosen = new List<SVec3>(chosen.Count - 1);
                for (int i = 0; i < chosen.Count; i++)
                    if (i != dc.chosenIdx) workChosen.Add(chosen[i]);

                // 选邻近 <=3 座可动新盾（按距缺口质心距离升序，不动已有盾）
                var nbrCands = new List<(float d2, int idx)>(workChosen.Count);
                for (int i = 0; i < workChosen.Count; i++)
                {
                    float d2 = SVec3.DistanceSquared(workChosen[i], dc.holeCenter);
                    if (d2 <= neighborChordSq)
                        nbrCands.Add((d2, i));
                }
                if (nbrCands.Count == 0) continue;

                nbrCands.Sort((a, b) =>
                {
                    int cmp = a.d2.CompareTo(b.d2);
                    return cmp != 0 ? cmp : a.idx.CompareTo(b.idx);
                });
                int nCount = Math.Min(MaxNeighbors, nbrCands.Count);

                var workGens = BuildCombinedGens(initNorm, workChosen, genRadius);
                bool reachedTarget = false;

                for (int round = 0; round < MaxCoordRounds && !reachedTarget; round++)
                {
                    bool anyMoved = false;
                    for (int ni = 0; ni < nCount && !reachedTarget; ni++)
                    {
                        ct.ThrowIfCancellationRequested();
                        int tIdx = nbrCands[ni].idx;
                        int gIdx = initCount + tIdx;
                        SVec3 oldPos = workChosen[tIdx];

                        // 计算去掉 workGens[gIdx] 后的精确活跃顶点集 A_t（A_t 外所有顶点恒 1000）
                        int activeCount = BuildWithoutShieldActiveSet(
                            workGens, gIdx, mesh, fullShield, effK,
                            prefixAcc, prefixCutSq, withoutVals, activeVertsBuf, activeWeightBuf);

                        if (activeCount == 0)
                        {
                            // 去掉该盾也已满覆盖，直接达标
                            reachedTarget = true;
                            break;
                        }

                        // 按缺口深度降序排活跃顶点，最大化分支定界早退效率
                        Array.Sort(activeWeightBuf, activeVertsBuf, 0, activeCount);
                        Array.Reverse(activeVertsBuf, 0, activeCount);

                        // 评估当前位置 oldPos 在活跃集上的精确缺口并求当前缺口质心
                        EvalActiveForCandidate(
                            workGens, gIdx, oldPos.X * genRadius, oldPos.Y * genRadius, oldPos.Z * genRadius,
                            mesh, meshGameVerts, fullShield, effK,
                            prefixAcc, prefixCutSq, withoutVals, activeVertsBuf, activeCount,
                            long.MaxValue, out long bestFillDef, out long bestDefDef, out double bestFloatSum,
                            out double holeCx, out double holeCy, out double holeCz, out int curHoleCount);

                        long bestObjDef = fullShield ? (bestFillDef + bestDefDef) : bestDefDef;
                        if (fullShield
                            ? (maxSum - bestFillDef >= targetFillSum && maxSum - bestDefDef >= targetDefSum)
                            : (maxSum - bestDefDef >= targetDefSum))
                        {
                            reachedTarget = true;
                            break;
                        }

                        // 收集 oldPos 周围候选位置，朝缺口质心方向牵引 + 均匀采样
                        nearBuf.Clear();
                        candBucket.QueryInto(oldPos, moveRadiusDeg, nearBuf);
                        if (nearBuf.Count == 0) continue;

                        SVec3 pullTarget = oldPos;
                        if (curHoleCount > 0)
                        {
                            double pLen2 = holeCx * holeCx + holeCy * holeCy + holeCz * holeCz;
                            if (pLen2 > 1e-8)
                            {
                                float invH = (float)(1.0 / Math.Sqrt(pLen2));
                                float tx = oldPos.X + 0.4f * ((float)(holeCx * invH) - oldPos.X);
                                float ty = oldPos.Y + 0.4f * ((float)(holeCy * invH) - oldPos.Y);
                                float tz = oldPos.Z + 0.4f * ((float)(holeCz * invH) - oldPos.Z);
                                float tLen = (float)Math.Sqrt(tx * tx + ty * ty + tz * tz);
                                if (tLen > 1e-6f)
                                    pullTarget = new SVec3(tx / tLen, ty / tLen, tz / tLen);
                            }
                        }

                        var validMoves = new List<(float dist2, int origIdx, SVec3 dir)>(nearBuf.Count);
                        for (int k = 0; k < nearBuf.Count; k++)
                        {
                            int ci = nearBuf[k];
                            var c = candGameDirs[ci];
                            if (SVec3.DistanceSquared(c, oldPos) < 1e-6f) continue;
                            if (IsTooClose(c, initNorm, workChosen, tIdx, cos3Deg)) continue;
                            validMoves.Add((SVec3.DistanceSquared(c, pullTarget), ci, c));
                        }
                        if (validMoves.Count == 0) continue;

                        validMoves.Sort((a, b) =>
                        {
                            int cmp = a.dist2.CompareTo(b.dist2);
                            return cmp != 0 ? cmp : a.origIdx.CompareTo(b.origIdx);
                        });

                        var moveCands = new List<SVec3>(MaxMoveCands);
                        int nearTake = Math.Min(20, validMoves.Count);
                        for (int k = 0; k < nearTake; k++) moveCands.Add(validMoves[k].dir);
                        if (validMoves.Count > nearTake)
                        {
                            int rem = validMoves.Count - nearTake;
                            int spreadTake = Math.Min(MaxMoveCands - nearTake, rem);
                            for (int k = 0; k < spreadTake; k++)
                            {
                                int idx = nearTake + (int)((long)k * rem / spreadTake);
                                moveCands.Add(validMoves[idx].dir);
                            }
                        }

                        SVec3? bestPos = null;
                        for (int k = 0; k < moveCands.Count; k++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var cn = SVec3.Normalize(moveCands[k]);
                            bool finished = EvalActiveForCandidate(
                                workGens, gIdx, cn.X * genRadius, cn.Y * genRadius, cn.Z * genRadius,
                                mesh, meshGameVerts, fullShield, effK,
                                prefixAcc, prefixCutSq, withoutVals, activeVertsBuf, activeCount,
                                bestObjDef, out long candFillDef, out long candDefDef, out double candFloatSum,
                                out _, out _, out _, out _);
                            if (!finished) continue;

                            long candObjDef = fullShield ? (candFillDef + candDefDef) : candDefDef;
                            bool better = fullShield
                                ? (candObjDef < bestObjDef
                                   || (candObjDef == bestObjDef && candFillDef < bestFillDef)
                                   || (candObjDef == bestObjDef && candFillDef == bestFillDef && candFloatSum > bestFloatSum + 1e-4))
                                : (candDefDef < bestDefDef
                                   || (candDefDef == bestDefDef && candFloatSum > bestFloatSum + 1e-4));

                            if (better)
                            {
                                bestObjDef = candObjDef;
                                bestFillDef = candFillDef;
                                bestDefDef = candDefDef;
                                bestFloatSum = candFloatSum;
                                bestPos = cn;

                                if (fullShield
                                    ? (maxSum - bestFillDef >= targetFillSum && maxSum - bestDefDef >= targetDefSum)
                                    : (maxSum - bestDefDef >= targetDefSum))
                                {
                                    reachedTarget = true;
                                    break;
                                }
                            }
                        }

                        if (bestPos.HasValue)
                        {
                            workChosen[tIdx] = bestPos.Value;
                            workGens[gIdx] = new SVec3(
                                bestPos.Value.X * genRadius,
                                bestPos.Value.Y * genRadius,
                                bestPos.Value.Z * genRadius);
                            anyMoved = true;
                        }
                    }

                    if (!anyMoved) break;
                }

                if (reachedTarget)
                {
                    // 提交前做全局精确复验；满盾已达标时同步校验多建造序稳健性，避免压成正序刀刃解
                    var verify = EvaluateWithSamples(workGens, mesh, effK, ct);
                    bool exactOk = fullShield
                        ? (verify.FillSum >= targetFillSum && verify.DefSum >= targetDefSum)
                        : (verify.DefSum >= targetDefSum);
                    if (exactOk && fullShield && targetFillSum >= maxSum)
                    {
                        var multiVerify = EvaluateMultiOrderWithSamples(workGens, mesh, effK, true, ct);
                        if (multiVerify.FillRatio < MultiOrderFullTargetRatio)
                            exactOk = false;
                    }
                    if (exactOk)
                    {
                        chosen.Clear();
                        chosen.AddRange(workChosen);
                        prunedCount++;
                        // 顺带执行一次精确剪枝，确保移动后若出现新的冗余新盾也被立刻清理
                        state = RunExactPrune(chosen, initNorm, mesh, meshGameVerts, fullShield,
                            genRadius, effK, targetFillSum, targetDefSum, ref prunedCount, ct);
                        reduced = true;
                        break;
                    }
                }
            }

            if (!reduced) break;
        }
    }

    /// <summary>
    /// 计算移除 workGens[gIdx] 后所有未满 1000 分的活跃顶点集 A_t，同时填充前缀 accBefore 与无该塔的样本基准值。
    /// </summary>
    private static int BuildWithoutShieldActiveSet(
        SVec3[] workGens, int gIdx, MeshSamples mesh, bool fullShield, float effK,
        float[] prefixAcc, float[] prefixCutSq, float[] withoutVals,
        int[] activeVerts, int[] activeWeights)
    {
        int vCount = mesh.VertexCount;
        int spv = fullShield ? 5 : 1;
        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        var pxArr = mesh.Px;
        var pyArr = mesh.Py;
        var pzArr = mesh.Pz;
        int startSuffix = gIdx + 1;

        int activeCount = 0;
        for (int v = 0; v < vCount; v++)
        {
            int vBase = v * 5;
            int fBase = v * spv;
            for (int s = 0; s < spv; s++)
            {
                float px = pxArr[vBase + s];
                float py = pyArr[vBase + s];
                float pz = pzArr[vBase + s];

                float pre = EvalAccPrefix(px, py, pz, workGens, gIdx, invHalfR, halfR, effK);
                prefixAcc[fBase + s] = pre;
                if (pre >= 1f)
                {
                    withoutVals[fBase + s] = 1f;
                }
                else
                {
                    float dCut = (pre <= effK ? (1f + effK - pre) : 1f) + CutoffMargin;
                    float cutR = dCut * halfR;
                    prefixCutSq[fBase + s] = cutR * cutR;
                    withoutVals[fBase + s] = EvalPointFrom(px, py, pz, workGens, startSuffix, pre, invHalfR, halfR, effK);
                }
            }

            if (fullShield)
            {
                ScoreFill(withoutVals[fBase], withoutVals[fBase + 1], withoutVals[fBase + 2],
                    withoutVals[fBase + 3], withoutVals[fBase + 4], out int fi, out _);
                ScoreDef(withoutVals[fBase], planetRadius, out int di, out _);
                if (fi < 1000 || di < 1000)
                {
                    activeVerts[activeCount] = v;
                    activeWeights[activeCount] = (1000 - fi) + (1000 - di);
                    activeCount++;
                }
            }
            else
            {
                ScoreDef(withoutVals[fBase], planetRadius, out int di, out _);
                if (di < 1000)
                {
                    activeVerts[activeCount] = v;
                    activeWeights[activeCount] = 1000 - di;
                    activeCount++;
                }
            }
        }
        return activeCount;
    }

    /// <summary>
    /// 在活跃顶点集 A_t 上精确评估将 workGens[gIdx] 置于 (gx, gy, gz) 的总缺口分；
    /// 超过 <paramref name="abortObjDef"/> 时立刻分支定界早退（返回 false）。
    /// </summary>
    private static bool EvalActiveForCandidate(
        SVec3[] workGens, int gIdx, float gx, float gy, float gz,
        MeshSamples mesh, SVec3[] meshGameVerts, bool fullShield, float effK,
        float[] prefixAcc, float[] prefixCutSq, float[] withoutVals,
        int[] activeVerts, int activeCount, long abortObjDef,
        out long fillDef, out long defDef, out double floatSum,
        out double holeCx, out double holeCy, out double holeCz, out int holeCount)
    {
        int spv = fullShield ? 5 : 1;
        float planetRadius = mesh.PlanetRadius;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        var pxArr = mesh.Px;
        var pyArr = mesh.Py;
        var pzArr = mesh.Pz;
        int startSuffix = gIdx + 1;
        bool trackCentroid = abortObjDef == long.MaxValue;

        fillDef = 0;
        defDef = 0;
        floatSum = 0.0;
        holeCx = 0.0;
        holeCy = 0.0;
        holeCz = 0.0;
        holeCount = 0;

        for (int a = 0; a < activeCount; a++)
        {
            int v = activeVerts[a];
            int vBase = v * 5;
            int fBase = v * spv;

            if (fullShield)
            {
                float v0 = EvalReplaceSingle(pxArr[vBase], pyArr[vBase], pzArr[vBase],
                    gx, gy, gz, prefixAcc[fBase], prefixCutSq[fBase], withoutVals[fBase],
                    workGens, startSuffix, invHalfR, halfR, effK);
                float v1 = EvalReplaceSingle(pxArr[vBase + 1], pyArr[vBase + 1], pzArr[vBase + 1],
                    gx, gy, gz, prefixAcc[fBase + 1], prefixCutSq[fBase + 1], withoutVals[fBase + 1],
                    workGens, startSuffix, invHalfR, halfR, effK);
                float v2 = EvalReplaceSingle(pxArr[vBase + 2], pyArr[vBase + 2], pzArr[vBase + 2],
                    gx, gy, gz, prefixAcc[fBase + 2], prefixCutSq[fBase + 2], withoutVals[fBase + 2],
                    workGens, startSuffix, invHalfR, halfR, effK);
                float v3 = EvalReplaceSingle(pxArr[vBase + 3], pyArr[vBase + 3], pzArr[vBase + 3],
                    gx, gy, gz, prefixAcc[fBase + 3], prefixCutSq[fBase + 3], withoutVals[fBase + 3],
                    workGens, startSuffix, invHalfR, halfR, effK);
                float v4 = EvalReplaceSingle(pxArr[vBase + 4], pyArr[vBase + 4], pzArr[vBase + 4],
                    gx, gy, gz, prefixAcc[fBase + 4], prefixCutSq[fBase + 4], withoutVals[fBase + 4],
                    workGens, startSuffix, invHalfR, halfR, effK);

                ScoreFill(v0, v1, v2, v3, v4, out int fi, out float ff);
                ScoreDef(v0, planetRadius, out int di, out _);
                fillDef += (1000 - fi);
                defDef += (1000 - di);
                floatSum += ff;

                if (fillDef + defDef > abortObjDef) return false;
                if (trackCentroid && (fi < 1000 || di < 1000))
                {
                    var mv = meshGameVerts[v];
                    holeCx += mv.X;
                    holeCy += mv.Y;
                    holeCz += mv.Z;
                    holeCount++;
                }
            }
            else
            {
                float v0 = EvalReplaceSingle(pxArr[vBase], pyArr[vBase], pzArr[vBase],
                    gx, gy, gz, prefixAcc[fBase], prefixCutSq[fBase], withoutVals[fBase],
                    workGens, startSuffix, invHalfR, halfR, effK);
                ScoreDef(v0, planetRadius, out int di, out float df);
                defDef += (1000 - di);
                floatSum += df;

                if (defDef > abortObjDef) return false;
                if (trackCentroid && di < 1000)
                {
                    var mv = meshGameVerts[v];
                    holeCx += mv.X;
                    holeCy += mv.Y;
                    holeCz += mv.Z;
                    holeCount++;
                }
            }
        }
        return true;
    }

    /// <summary>在 prefixAcc 之后先应用候选塔 (gx,gy,gz)，再续跑 workGens[startSuffix..]；若候选塔无贡献直接返回 withoutVal。</summary>
    private static float EvalReplaceSingle(float px, float py, float pz,
        float gx, float gy, float gz, float preAcc, float preCutSq, float withoutVal,
        SVec3[] workGens, int startSuffix, float invHalfR, float halfR, float k)
    {
        if (preAcc >= 1f) return 1f;
        float dx = px - gx;
        float dy = py - gy;
        float dz = pz - gz;
        float distSq = dx * dx + dy * dy + dz * dz;
        if (distSq >= preCutSq) return withoutVal;

        float d = (float)Math.Sqrt(distSq) * invHalfR;
        float s = d > 1f ? 1f : d;
        float a = 1f - d * d;
        float b = 1f - d;
        float cur = a + s * (b - a);
        float h = 0.5f - 0.5f * (cur - preAcc) / k;
        if (h >= 1f) return withoutVal;

        float acc = h <= 0f ? cur : cur + h * (preAcc - cur) + k * h * (1f - h);
        if (acc >= 1f) return 1f;
        return EvalPointFrom(px, py, pz, workGens, startSuffix, acc, invHalfR, halfR, k);
    }

    /// <summary>
    /// 精确计算移除每座塔后对完整度与防降落覆盖的跌落值（用于诊断与测试）。
    /// 采用逐顶点单遍前向检查点：仅对饱和前触发 h &lt; 1 的塔从 accBefore[i] 续跑 i+1..n-1，
    /// 数学上与逐塔暴力重算等价且避免顺序 smax 非结合误差。
    /// </summary>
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

        float effK = k > 0.01f ? k : 2.1f;
        float genRadius = planetRadius + TowerOffset;
        var gens = ToGenPositions(allGameDirs, genRadius);
        var mesh = new MeshSamples(meshGameVerts, planetRadius);

        // 单塔特例：移除后为 0 塔（空列表评估结果为 0），与暴力版对任意 planetRadius 严格一致
        if (n == 1)
        {
            var fullSingle = EvaluateWithSamples(gens, mesh, effK, CancellationToken.None);
            res.FillDrops[0] = Math.Max(0.0, fullSingle.FillRatio);
            res.DefDrops[0] = Math.Max(0.0, fullSingle.DefenceRatio);
            if (res.FillDrops[0] <= 1e-6 && res.DefDrops[0] <= 1e-6)
                res.RedundantIndices.Add(0);
            return res;
        }

        int vCount = mesh.VertexCount;
        float halfR = 0.5f * planetRadius;
        float invHalfR = 1.0f / halfR;
        var pxArr = mesh.Px;
        var pyArr = mesh.Py;
        var pzArr = mesh.Pz;

        float initDCut = 1f + effK + CutoffMargin;
        float initCutR = initDCut * halfR;
        float initCutoffSq = initCutR * initCutR;

        // 逐顶点 L1 驻留工作区（仅 ~5*n*8 字节）
        var accBefore = new float[5 * n];
        var sampleTouchStamp = new int[5 * n];
        for (int i = 0; i < sampleTouchStamp.Length; i++) sampleTouchStamp[i] = -1;
        var vertTouchStamp = new int[n];
        for (int i = 0; i < n; i++) vertTouchStamp[i] = -1;
        var touchedTowers = new int[n];
        var fullVals = new float[5];

        var deltaFillSum = new long[n];
        var deltaDefSum = new long[n];
        long fullFillSum = 0;
        long fullDefSum = 0;

        for (int v = 0; v < vCount; v++)
        {
            int vBase = v * 5;
            int touchedCount = 0;

            for (int s = 0; s < 5; s++)
            {
                float px = pxArr[vBase + s];
                float py = pyArr[vBase + s];
                float pz = pzArr[vBase + s];
                int sBase = s * n;

                float acc = 0f;
                float cutoffSq = initCutoffSq;
                bool saturated = false;

                for (int i = 0; i < n; i++)
                {
                    var g = gens[i];
                    float dx = px - g.X;
                    float dy = py - g.Y;
                    float dz = pz - g.Z;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq >= cutoffSq) continue;

                    float d = (float)Math.Sqrt(distSq) * invHalfR;
                    float sv = d > 1f ? 1f : d;
                    float a = 1f - d * d;
                    float b = 1f - d;
                    float cur = a + sv * (b - a);
                    float h = 0.5f - 0.5f * (cur - acc) / effK;
                    if (h >= 1f) continue;

                    // 记录塔 i 在饱和前对样本 s 的实际贡献检查点
                    accBefore[sBase + i] = acc;
                    sampleTouchStamp[sBase + i] = v;
                    if (vertTouchStamp[i] != v)
                    {
                        vertTouchStamp[i] = v;
                        touchedTowers[touchedCount++] = i;
                    }

                    if (h <= 0f)
                        acc = cur;
                    else
                        acc = cur + h * (acc - cur) + effK * h * (1f - h);

                    if (acc >= 1f)
                    {
                        saturated = true;
                        break;
                    }

                    float newDCut = (acc <= effK ? (1f + effK - acc) : 1f) + CutoffMargin;
                    float newCutR = newDCut * halfR;
                    cutoffSq = newCutR * newCutR;
                }

                fullVals[s] = saturated ? 1f : FinishField(acc);
            }

            ScoreFill(fullVals[0], fullVals[1], fullVals[2], fullVals[3], fullVals[4], out int fullFi, out _);
            ScoreDef(fullVals[0], planetRadius, out int fullDi, out _);
            fullFillSum += fullFi;
            fullDefSum += fullDi;

            // 仅重算对该顶点至少 1 个样本有实际贡献的塔
            for (int t = 0; t < touchedCount; t++)
            {
                int i = touchedTowers[t];
                int startJ = i + 1;

                float w0 = sampleTouchStamp[i] == v
                    ? EvalPointFrom(pxArr[vBase], pyArr[vBase], pzArr[vBase], gens, startJ, accBefore[i], invHalfR, halfR, effK)
                    : fullVals[0];
                float w1 = sampleTouchStamp[n + i] == v
                    ? EvalPointFrom(pxArr[vBase + 1], pyArr[vBase + 1], pzArr[vBase + 1], gens, startJ, accBefore[n + i], invHalfR, halfR, effK)
                    : fullVals[1];
                float w2 = sampleTouchStamp[2 * n + i] == v
                    ? EvalPointFrom(pxArr[vBase + 2], pyArr[vBase + 2], pzArr[vBase + 2], gens, startJ, accBefore[2 * n + i], invHalfR, halfR, effK)
                    : fullVals[2];
                float w3 = sampleTouchStamp[3 * n + i] == v
                    ? EvalPointFrom(pxArr[vBase + 3], pyArr[vBase + 3], pzArr[vBase + 3], gens, startJ, accBefore[3 * n + i], invHalfR, halfR, effK)
                    : fullVals[3];
                float w4 = sampleTouchStamp[4 * n + i] == v
                    ? EvalPointFrom(pxArr[vBase + 4], pyArr[vBase + 4], pzArr[vBase + 4], gens, startJ, accBefore[4 * n + i], invHalfR, halfR, effK)
                    : fullVals[4];

                ScoreFill(w0, w1, w2, w3, w4, out int wFi, out _);
                ScoreDef(w0, planetRadius, out int wDi, out _);
                deltaFillSum[i] += (fullFi - wFi);
                deltaDefSum[i] += (fullDi - wDi);
            }
        }

        long maxSum = (long)vCount * 1000L;
        double fullFillRatio = (double)fullFillSum / maxSum;
        double fullDefRatio = (double)fullDefSum / maxSum;
        for (int i = 0; i < n; i++)
        {
            double withoutFillRatio = (double)(fullFillSum - deltaFillSum[i]) / maxSum;
            double withoutDefRatio = (double)(fullDefSum - deltaDefSum[i]) / maxSum;
            double fDrop = Math.Max(0.0, fullFillRatio - withoutFillRatio);
            double dDrop = Math.Max(0.0, fullDefRatio - withoutDefRatio);
            res.FillDrops[i] = fDrop;
            res.DefDrops[i] = dDrop;
            if (fDrop <= 1e-6 && dDrop <= 1e-6)
                res.RedundantIndices.Add(i);
        }
        return res;
    }

    // =========================================================================
    // 暴力对照基准（永久保留，原始无剪枝实现，用于独立精确度与性能回归验证）
    // =========================================================================

    /// <summary>暴力对照基准（低速）：逐顶点实时构造切平面并全量扫描全部护盾，无代数截断与早退。</summary>
    public static SimReport EvaluateBruteForce(IReadOnlyList<SVec3> unitGameDirs, SVec3[] meshGameVerts,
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
            EvaluateVertexRaw(meshGameVerts[i], gens, planetRadius, invHalfR, effK,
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

    /// <summary>暴力对照基准（低速）：原始补洞（48 候选全量重算）+ 原始倒序全量重评剪枝，用于对比验证。</summary>
    public static RefineResult RefineAndPruneBruteForce(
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

        // ---- 阶段 A：原始暴力补洞 ----
        for (int step = 0; step < maxPatch && candBucket != null; step++)
        {
            ct.ThrowIfCancellationRequested();
            var combined = BuildCombined(chosen);
            var report = EvaluateBruteForce(combined, meshGameVerts, planetRadius, effK, ct);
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
                EvaluateVertexRaw(meshGameVerts[vi], baseGens, planetRadius, invHalfR, effK,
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
                    EvaluateVertexRaw(meshGameVerts[vi], trialGens, planetRadius, invHalfR, effK,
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

        // ---- 阶段 B：原始暴力剪枝（绝不删除已有盾，只检查新盾）----
        var baseAfterPatch = EvaluateBruteForce(BuildCombined(chosen), meshGameVerts, planetRadius, effK, ct);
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
                var testReport = EvaluateBruteForce(BuildCombined(chosen, i), meshGameVerts, planetRadius, effK, ct);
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

        var finalReport = EvaluateBruteForce(BuildCombined(chosen), meshGameVerts, planetRadius, effK, ct);
        return new RefineResult
        {
            Dirs = chosen,
            FinalReport = finalReport,
            AddedCount = addedCount,
            PrunedCount = prunedCount,
        };
    }

    /// <summary>暴力对照基准（低速）：逐塔移除后调用 <see cref="EvaluateBruteForce"/> 全量重算。</summary>
    public static RedundancyReport FindRedundantTowersBruteForce(IReadOnlyList<SVec3> allGameDirs, SVec3[] meshGameVerts,
        float planetRadius = 200f, float k = 2.1f)
    {
        int n = allGameDirs.Count;
        var res = new RedundancyReport
        {
            FillDrops = new double[n],
            DefDrops = new double[n],
        };
        if (n == 0 || meshGameVerts.Length == 0) return res;

        var full = EvaluateBruteForce(allGameDirs, meshGameVerts, planetRadius, k);
        var without = new List<SVec3>(n - 1);
        for (int i = 0; i < n; i++)
        {
            without.Clear();
            for (int j = 0; j < n; j++)
                if (j != i) without.Add(allGameDirs[j]);
            var r = EvaluateBruteForce(without, meshGameVerts, planetRadius, k);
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
