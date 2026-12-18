using System;
using System.Collections.Generic;

namespace DSP.ShieldPlanner.Solver;

/// <summary>
/// 采样点覆盖状态增量追踪器（两级球面网格 CSR + 整桶计数）。
/// <para>
/// 目的：把 <c>SphereCoverSolver</c> 原来「全候选 × 全采样 ulong 掩码矩阵 + 每轮 O(候选×块数) 位运算」
/// 的贪心（26 万候选场景 ~10s 且峰值内存数百 MB）替换为增量式覆盖查询：
/// 每个采样点只记录被多少个覆盖源覆盖，候选增益经「粗格(4×4×4) → 细格(16×16×16) → 逐点」
/// 三级包围球剪枝得到精确值（整桶在内直接累加计数，整桶在外直接跳过，只有边界桶逐点测距）。
/// </para>
/// <para>
/// 判定口径与求解器一致：3D 弦长平方 <c>&lt;= ChordOf(alpha)^2</c>（float 逐点比较），
/// 因此与暴力实现逐点结果完全等价（见 <c>tests/SolverTest</c> 场景 20）。
/// </para>
/// <para>
/// 已有护盾覆盖用大哨兵计入同一计数（<see cref="InitSentinel"/>），
/// 从而「新盾增删」与「已有盾不参与新盾独占判定」在同一套计数里自洽，
/// 彻底避免旧实现阶段 3/5 反复拼接掩码导致的丢失已有盾覆盖类 bug。
/// </para>
/// </summary>
internal sealed class SampleCoverTracker
{
    /// <summary>已有护盾覆盖哨兵：远大于任何新盾计数，新盾增删绝不会把它减回 0 或误判为独占。</summary>
    internal const int InitSentinel = 1_000_000;

    private const int CoarseN = 4;
    private const int FineN = 16;
    private const int FinePerCoarse = FineN / CoarseN;          // 4
    private const int CoarseCells = CoarseN * CoarseN * CoarseN; // 64
    private const int Slots = CoarseCells * FinePerCoarse * FinePerCoarse * FinePerCoarse; // 4096
    private const float CellEps = 1e-4f;

    private struct Cell
    {
        public int Start;
        public int End;
        public float Cx;
        public float Cy;
        public float Cz;
        public float Radius;     // 包围球半径（含 CellEps 安全裕量）
        public float RejectR2;   // (r + Radius)^2：中心距离平方大于它 → 格内无点被覆盖
        public float AcceptR2;   // (r - Radius)^2：小于它 → 格内所有点被覆盖（-1 表示不适用）
        public int Uncovered;    // 格内未覆盖（计数为 0）采样点数
        public int Unique;       // 格内独占覆盖（计数为 1，不含已有盾哨兵）采样点数
    }

    private readonly int _sampleCount;
    private readonly float _r;
    private readonly float _r2;

    private readonly float[] _sx, _sy, _sz;
    private readonly int[] _coverCount;

    private readonly int[] _slotStart;     // 长度 Slots + 1（CSR 前缀和）
    private readonly Cell[] _fine;         // 长度 Slots
    private readonly Cell[] _coarse;       // 长度 CoarseCells
    private readonly int[] _fineNonEmpty;
    private readonly int[] _coarseNonEmpty;

    private int _uncoveredTotal;

    public SampleCoverTracker(SVec3[] samples, double alphaDeg)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        _sampleCount = samples.Length;
        _r = SphereMath.ChordOf(alphaDeg);
        _r2 = _r * _r;

        _sx = new float[_sampleCount];
        _sy = new float[_sampleCount];
        _sz = new float[_sampleCount];
        _coverCount = new int[_sampleCount];
        _slotStart = new int[Slots + 1];
        _fine = new Cell[Slots];
        _coarse = new Cell[CoarseCells];

        // 1) 计数 → 2) 前缀和 → 3) 按 (粗格, 粗内细格) 重排（CSR；粗格区间因此天然连续）
        for (int i = 0; i < _sampleCount; i++)
        {
            var p = samples[i];
            _slotStart[SlotOf(p.X, p.Y, p.Z) + 1]++;
        }
        for (int s = 0; s < Slots; s++) _slotStart[s + 1] += _slotStart[s];

        var cursor = new int[Slots];
        Array.Copy(_slotStart, cursor, Slots);
        for (int i = 0; i < _sampleCount; i++)
        {
            var p = samples[i];
            int k = cursor[SlotOf(p.X, p.Y, p.Z)]++;
            _sx[k] = p.X;
            _sy[k] = p.Y;
            _sz[k] = p.Z;
        }

        int fineCount = 0, coarseCount = 0;
        for (int s = 0; s < Slots; s++) if (_slotStart[s + 1] > _slotStart[s]) fineCount++;
        for (int c = 0; c < CoarseCells; c++)
            if (_slotStart[c * 64 + 64] > _slotStart[c * 64]) coarseCount++;
        _fineNonEmpty = new int[fineCount];
        _coarseNonEmpty = new int[coarseCount];
        fineCount = 0;
        coarseCount = 0;
        for (int s = 0; s < Slots; s++) if (_slotStart[s + 1] > _slotStart[s]) _fineNonEmpty[fineCount++] = s;
        for (int c = 0; c < CoarseCells; c++)
            if (_slotStart[c * 64 + 64] > _slotStart[c * 64]) _coarseNonEmpty[coarseCount++] = c;

        BuildCells();
    }

    /// <summary>采样点总数。</summary>
    public int SampleCount => _sampleCount;

    /// <summary>当前未覆盖采样点数（已被已有护盾覆盖的不计入）。</summary>
    public int UncoveredTotal => _uncoveredTotal;

    /// <summary>已覆盖采样点数。</summary>
    public int CoveredTotal => _sampleCount - _uncoveredTotal;

    private static int BucketOf(float v, int n)
    {
        int b = (int)((v + 1.0f) * 0.5f * n);
        return b < 0 ? 0 : (b >= n ? n - 1 : b);
    }

    /// <summary>槽号 = (粗格号 &lt;&lt; 6) + 粗内细格号，保证粗格区间与粗内细格区间都连续。</summary>
    private static int SlotOf(float x, float y, float z)
    {
        int fx = BucketOf(x, FineN), fy = BucketOf(y, FineN), fz = BucketOf(z, FineN);
        int coarse = ((fx >> 2) * CoarseN + (fy >> 2)) * CoarseN + (fz >> 2);
        int local = ((fx & 3) * FinePerCoarse + (fy & 3)) * FinePerCoarse + (fz & 3);
        return coarse * 64 + local;
    }

    private void BuildCells()
    {
        double r = _r;
        for (int s = 0; s < Slots; s++)
        {
            int start = _slotStart[s];
            int end = _slotStart[s + 1];
            if (end <= start) continue;
            InitCell(ref _fine[s], start, end, r);
            _fine[s].Uncovered = end - start;
        }
        for (int c = 0; c < CoarseCells; c++)
        {
            int start = _slotStart[c * 64];
            int end = _slotStart[c * 64 + 64];
            if (end <= start) continue;
            InitCell(ref _coarse[c], start, end, r);
            int uncovered = 0;
            for (int l = 0; l < 64; l++) uncovered += _fine[c * 64 + l].Uncovered;
            _coarse[c].Uncovered = uncovered;
        }
        _uncoveredTotal = _sampleCount;
    }

    private void InitCell(ref Cell cell, int start, int end, double r)
    {
        double sx = 0.0, sy = 0.0, sz = 0.0;
        for (int k = start; k < end; k++)
        {
            sx += _sx[k];
            sy += _sy[k];
            sz += _sz[k];
        }
        double cnt = end - start;
        float cx = (float)(sx / cnt);
        float cy = (float)(sy / cnt);
        float cz = (float)(sz / cnt);

        double maxSq = 0.0;
        for (int k = start; k < end; k++)
        {
            double dx = _sx[k] - cx, dy = _sy[k] - cy, dz = _sz[k] - cz;
            double d2 = dx * dx + dy * dy + dz * dz;
            if (d2 > maxSq) maxSq = d2;
        }
        double radius = Math.Sqrt(maxSq) + CellEps;

        cell.Start = start;
        cell.End = end;
        cell.Cx = cx;
        cell.Cy = cy;
        cell.Cz = cz;
        cell.Radius = (float)radius;
        // 保守：外扩后按 double 计算，再留相对余量吸收 float 存储舍入（宁可多测，绝不漏点/误整桶）
        cell.RejectR2 = (float)((r + radius) * (r + radius) * (1.0 + 1e-6));
        double inner = r - radius;
        cell.AcceptR2 = inner > 0.0 ? (float)(inner * inner * (1.0 - 1e-6)) : -1f;
    }

    private static float Dist2(float px, float py, float pz, float cx, float cy, float cz)
    {
        float dx = px - cx, dy = py - cy, dz = pz - cz;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary>把一个新护盾加入覆盖：逐点累加计数，并同步未覆盖计数。</summary>
    public void AddShield(SVec3 dir) => ApplyShield(dir, add: true, sentinel: false);

    /// <summary>移除一个护盾的覆盖（与 <see cref="AddShield"/> 严格对称）。</summary>
    public void RemoveShield(SVec3 dir) => ApplyShield(dir, add: false, sentinel: false);

    /// <summary>把已有护盾加入覆盖（计数写哨兵，永不参与新盾独占判定）。</summary>
    public void AddInitialShield(SVec3 dir) => ApplyShield(dir, add: true, sentinel: true);

    private void ApplyShield(SVec3 dir, bool add, bool sentinel)
    {
        float r2 = _r2;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            bool coarseInside = cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2;

            int deltaCoarse = 0;
            int deltaCoarseUnique = 0;
            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.End <= fc.Start) continue;

                bool inside = coarseInside;
                if (!inside)
                {
                    float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                    if (d2f > fc.RejectR2) continue;
                    inside = fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2;
                }

                int delta = 0;
                int deltaUnique = 0;
                if (add)
                {
                    if (sentinel)
                    {
                        if (inside)
                        {
                            for (int k = fc.Start; k < fc.End; k++)
                            {
                                int n = _coverCount[k];
                                if (n >= InitSentinel) continue;
                                _coverCount[k] = InitSentinel;
                                if (n == 0) delta++;
                                else if (n == 1) deltaUnique--;
                            }
                        }
                        else
                        {
                            for (int k = fc.Start; k < fc.End; k++)
                            {
                                int n = _coverCount[k];
                                if (n >= InitSentinel) continue;
                                if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) > r2) continue;
                                _coverCount[k] = InitSentinel;
                                if (n == 0) delta++;
                                else if (n == 1) deltaUnique--;
                            }
                        }
                    }
                    else
                    {
                        if (inside)
                        {
                            for (int k = fc.Start; k < fc.End; k++)
                            {
                                int n = _coverCount[k];
                                if (n >= InitSentinel) continue;
                                _coverCount[k] = n + 1;
                                if (n == 0) { delta++; deltaUnique++; }
                                else if (n == 1) deltaUnique--;
                            }
                        }
                        else
                        {
                            for (int k = fc.Start; k < fc.End; k++)
                            {
                                int n = _coverCount[k];
                                if (n >= InitSentinel) continue;
                                if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) > r2) continue;
                                _coverCount[k] = n + 1;
                                if (n == 0) { delta++; deltaUnique++; }
                                else if (n == 1) deltaUnique--;
                            }
                        }
                    }
                }
                else
                {
                    if (inside)
                    {
                        for (int k = fc.Start; k < fc.End; k++)
                        {
                            int n = _coverCount[k];
                            if (n == 0 || n >= InitSentinel) continue;
                            int nv = n - 1;
                            _coverCount[k] = nv;
                            if (nv == 0) { delta++; deltaUnique--; }
                            else if (nv == 1) deltaUnique++;
                        }
                    }
                    else
                    {
                        for (int k = fc.Start; k < fc.End; k++)
                        {
                            int n = _coverCount[k];
                            if (n == 0 || n >= InitSentinel) continue;
                            if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) > r2) continue;
                            int nv = n - 1;
                            _coverCount[k] = nv;
                            if (nv == 0) { delta++; deltaUnique--; }
                            else if (nv == 1) deltaUnique++;
                        }
                    }
                }
                if (delta != 0)
                {
                    if (add)
                    {
                        _fine[s].Uncovered -= delta;
                        _uncoveredTotal -= delta;
                        deltaCoarse += delta;
                    }
                    else
                    {
                        _fine[s].Uncovered += delta;
                        _uncoveredTotal += delta;
                        deltaCoarse += delta;
                    }
                }
                if (deltaUnique != 0)
                {
                    _fine[s].Unique += deltaUnique;
                    deltaCoarseUnique += deltaUnique;
                }
            }
            if (deltaCoarse != 0)
            {
                if (add) _coarse[c].Uncovered -= deltaCoarse;
                else _coarse[c].Uncovered += deltaCoarse;
            }
            if (deltaCoarseUnique != 0)
                _coarse[c].Unique += deltaCoarseUnique;
        }
    }

    /// <summary>某方向作为新护盾的精确增益（新增覆盖的采样点数）。</summary>
    public int ExactGain(SVec3 dir)
    {
        if (_uncoveredTotal <= 0) return 0;
        int gain = 0;
        float r2 = _r2;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Uncovered <= 0) continue;
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            if (cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2)
            {
                gain += cc.Uncovered;
                continue;
            }

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Uncovered <= 0) continue;
                float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fc.RejectR2) continue;
                if (fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2)
                {
                    gain += fc.Uncovered;
                    continue;
                }
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (_coverCount[k] != 0) continue;
                    if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) <= r2) gain++;
                }
            }
        }
        return gain;
    }

    /// <summary>
    /// 候选桶的增益上界：桶内任意位置作为护盾，最多能取得的未覆盖采样点数。
    /// 覆盖半径放宽到「查询半径 + 桶半径」，只累加有交集桶的未覆盖计数（绝不逐点）。
    /// </summary>
    public int CellUpperBound(float cx, float cy, float cz, float cellRadius)
    {
        if (_uncoveredTotal <= 0) return 0;
        double reach = _r + cellRadius + CellEps;
        int bound = 0;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Uncovered <= 0) continue;
            double cellReach = reach + cc.Radius;
            float d2c = Dist2(cx, cy, cz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cellReach * cellReach * (1.0 + 1e-6)) continue;
            double innerC = reach - cc.Radius;
            if (innerC > 0.0 && d2c <= innerC * innerC)
            {
                bound += cc.Uncovered;
                continue;
            }

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Uncovered <= 0) continue;
                double fineReach = reach + fc.Radius;
                float d2f = Dist2(cx, cy, cz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fineReach * fineReach * (1.0 + 1e-6)) continue;
                bound += fc.Uncovered;
            }
        }
        return bound;
    }

    /// <summary>该方向覆盖范围内是否全部已被 ≥2 个覆盖源覆盖（可安全删除该护盾）。</summary>
    public bool IsRedundant(SVec3 dir)
    {
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Unique <= 0) continue;
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            if (cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2) return false;

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Unique <= 0) continue;
                float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fc.RejectR2) continue;
                if (fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2) return false;
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (_coverCount[k] != 1) continue;
                    if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) <= _r2) return false;
                }
            }
        }
        return true;
    }

    /// <summary>该方向覆盖的采样点中「只有它覆盖」的数量（独占覆盖数）。</summary>
    public int CountUnique(SVec3 dir)
    {
        int n = 0;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Unique <= 0) continue;
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            if (cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2)
            {
                n += cc.Unique;
                continue;
            }

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Unique <= 0) continue;
                float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fc.RejectR2) continue;
                if (fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2)
                {
                    n += fc.Unique;
                    continue;
                }
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (_coverCount[k] != 1) continue;
                    if (Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) <= _r2) n++;
                }
            }
        }
        return n;
    }

    /// <summary>该方向覆盖的采样点总数（用于估计单盾容量）。</summary>
    public int CountCovered(SVec3 dir)
    {
        int n = 0;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            if (cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2)
            {
                n += cc.End - cc.Start;
                continue;
            }

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.End <= fc.Start) continue;
                float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fc.RejectR2) continue;
                bool inside = fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2;
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (inside || Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) <= _r2) n++;
                }
            }
        }
        return n;
    }

    /// <summary>收集该方向独占覆盖（只有它覆盖）的采样点坐标。</summary>
    public void CollectUnique(SVec3 dir, List<SVec3> dst)
    {
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Unique <= 0) continue;
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;
            bool coarseInside = cc.AcceptR2 >= 0f && d2c <= cc.AcceptR2;

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Unique <= 0) continue;
                bool inside = coarseInside;
                if (!inside)
                {
                    float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                    if (d2f > fc.RejectR2) continue;
                    inside = fc.AcceptR2 >= 0f && d2f <= fc.AcceptR2;
                }
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (_coverCount[k] != 1) continue;
                    if (inside || Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]) <= _r2)
                        dst.Add(new SVec3(_sx[k], _sy[k], _sz[k]));
                }
            }
        }
    }

    /// <summary>该方向独占覆盖样本中的最大距离平方；无独占样本返回 -1。</summary>
    public float MaxUniqueDistSq(SVec3 dir)
    {
        float best = -1f;
        float px = dir.X, py = dir.Y, pz = dir.Z;
        for (int ci = 0; ci < _coarseNonEmpty.Length; ci++)
        {
            int c = _coarseNonEmpty[ci];
            var cc = _coarse[c];
            if (cc.Unique <= 0) continue;
            float d2c = Dist2(px, py, pz, cc.Cx, cc.Cy, cc.Cz);
            if (d2c > cc.RejectR2) continue;

            int firstSlot = c * 64;
            for (int l = 0; l < 64; l++)
            {
                int s = firstSlot + l;
                var fc = _fine[s];
                if (fc.Unique <= 0) continue;
                float d2f = Dist2(px, py, pz, fc.Cx, fc.Cy, fc.Cz);
                if (d2f > fc.RejectR2) continue;
                for (int k = fc.Start; k < fc.End; k++)
                {
                    if (_coverCount[k] != 1) continue;
                    float d2 = Dist2(px, py, pz, _sx[k], _sy[k], _sz[k]);
                    if (d2 <= _r2 && d2 > best) best = d2;
                }
            }
        }
        return best;
    }

    /// <summary>收集当前全部未覆盖采样点。</summary>
    public void CollectUncovered(List<SVec3> dst)
    {
        for (int fi = 0; fi < _fineNonEmpty.Length; fi++)
        {
            int s = _fineNonEmpty[fi];
            var fc = _fine[s];
            if (fc.Uncovered <= 0) continue;
            for (int k = fc.Start; k < fc.End; k++)
                if (_coverCount[k] == 0) dst.Add(new SVec3(_sx[k], _sy[k], _sz[k]));
        }
    }
}

/// <summary>
/// 定长数组最大堆（netstandard2.0 无 PriorityQueue）。排序规则与「遍历候选 0..N-1、严格大于才替换」
/// 完全一致：上界大者优先 → 最小原始下标小者优先 → 已展开单体优先于未展开桶（确定性保证）。
/// </summary>
internal sealed class CandidateHeap
{
    public struct Entry
    {
        public int Bound;
        public int MinIdx;
        public int Id;        // IsCell ? 粗格号 : 候选下标
        public int EvalIter;  // 最近一次求值的迭代号（CELF 惰性求值）
        public bool IsCell;
    }

    private Entry[] _items;
    private int _count;

    public CandidateHeap(int capacity)
    {
        _items = new Entry[capacity < 16 ? 16 : capacity];
        _count = 0;
    }

    public int Count => _count;

    public Entry Top => _items[0];

    public void Clear() => _count = 0;

    private static bool Higher(in Entry a, in Entry b)
    {
        if (a.Bound != b.Bound) return a.Bound > b.Bound;
        if (a.MinIdx != b.MinIdx) return a.MinIdx < b.MinIdx;
        if (a.IsCell != b.IsCell) return !a.IsCell;
        return false;
    }

    public void Push(Entry e)
    {
        if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        int i = _count++;
        _items[i] = e;
        while (i > 0)
        {
            int parent = (i - 1) >> 1;
            if (!Higher(_items[i], _items[parent])) break;
            var tmp = _items[parent];
            _items[parent] = _items[i];
            _items[i] = tmp;
            i = parent;
        }
    }

    public Entry Pop()
    {
        var top = _items[0];
        _count--;
        if (_count > 0)
        {
            _items[0] = _items[_count];
            int i = 0;
            while (true)
            {
                int left = (i << 1) + 1;
                if (left >= _count) break;
                int best = left;
                int right = left + 1;
                if (right < _count && Higher(_items[right], _items[left])) best = right;
                if (!Higher(_items[best], _items[i])) break;
                var tmp = _items[i];
                _items[i] = _items[best];
                _items[best] = tmp;
                i = best;
            }
        }
        return top;
    }
}
