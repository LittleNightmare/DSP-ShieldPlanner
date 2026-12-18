using System;
using System.Collections.Generic;


namespace DSP.ShieldPlanner.Solver;

/// <summary>极简 3D 向量（纯算法库零依赖，避免 System.Numerics.Vectors 分发问题）。</summary>
public struct SVec3
{
    public float X, Y, Z;

    public SVec3(float x, float y, float z) { X = x; Y = y; Z = z; }

    public float Length()
    {
        double d = (double)X * X + (double)Y * Y + (double)Z * Z;
        return (float)Math.Sqrt(d);
    }

    public static SVec3 Normalize(SVec3 v)
    {
        float l = v.Length();
        if (l < 1e-12f) return new SVec3(0, 0, 1);
        return new SVec3(v.X / l, v.Y / l, v.Z / l);
    }

    public static float Dot(SVec3 a, SVec3 b)
        => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static float DistanceSquared(SVec3 a, SVec3 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}

/// <summary>球面基础几何：Fibonacci 采样、经纬度转换、弦长判定。</summary>
public static class SphereMath
{
    /// <summary>Fibonacci 球面均匀采样（单位向量）。</summary>
    public static SVec3[] FibSphere(int n)
    {
        var pts = new SVec3[n];
        double ga = Math.PI * (3.0 - Math.Sqrt(5.0));
        for (int i = 0; i < n; i++)
        {
            double y = 1.0 - 2.0 * (i + 0.5) / n;
            double r = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double th = ga * i;
            pts[i] = new SVec3((float)(r * Math.Cos(th)), (float)(r * Math.Sin(th)), (float)y);
        }
        return pts;
    }

    /// <summary>经纬度(度) → 单位向量。lat∈[-90,90]，lon∈[0,360)。</summary>
    public static SVec3 LatLon(double latDeg, double lonDeg)
    {
        double lat = latDeg * Math.PI / 180.0;
        double lon = lonDeg * Math.PI / 180.0;
        return new SVec3(
            (float)(Math.Cos(lat) * Math.Cos(lon)),
            (float)(Math.Cos(lat) * Math.Sin(lon)),
            (float)Math.Sin(lat));
    }

    /// <summary>以 dir 为极轴，偏移 latDeg 角、方位 lonDeg 的单位向量（就近搜索用）。</summary>
    public static SVec3 LatLonDir(double latDeg, double lonDeg, SVec3 dir)
    {
        var z = dir;
        var up = Math.Abs(z.Y) < 0.9 ? new SVec3(0, 1, 0) : new SVec3(1, 0, 0);
        var x = SVec3.Normalize(Cross(up, z));
        var y = Cross(z, x);
        double la = latDeg * Math.PI / 180.0, lo = lonDeg * Math.PI / 180.0;
        var p = new SVec3(
            (float)(z.X * Math.Cos(la) + (x.X * Math.Cos(lo) + y.X * Math.Sin(lo)) * Math.Sin(la)),
            (float)(z.Y * Math.Cos(la) + (x.Y * Math.Cos(lo) + y.Y * Math.Sin(lo)) * Math.Sin(la)),
            (float)(z.Z * Math.Cos(la) + (x.Z * Math.Cos(lo) + y.Z * Math.Sin(lo)) * Math.Sin(la)));
        return SVec3.Normalize(p);
    }

    private static SVec3 Cross(SVec3 a, SVec3 b)
        => new SVec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>单位向量 → (latDeg, lonDeg)。</summary>
    public static (double lat, double lon) ToLatLon(SVec3 v)
    {
        double len = v.Length();
        double lat = Math.Asin(Clamp(v.Z / len, -1.0, 1.0)) * 180.0 / Math.PI;
        double lon = Math.Atan2(v.Y, v.X) * 180.0 / Math.PI;
        if (lon < 0) lon += 360.0;
        return (lat, lon);
    }

    /// <summary>角距离(度)对应的 3D 弦长（欧氏阈值，覆盖判定用）。</summary>
    public static float ChordOf(double alphaDeg)
        => 2.0f * (float)Math.Sin(alphaDeg * Math.PI / 360.0);

    /// <summary>两单位向量角距离(度)。</summary>
    public static double AngleDeg(SVec3 a, SVec3 b)
    {
        float d = SVec3.Dot(a, b);
        d = Clamp(d, -1f, 1f);
        return Math.Acos(d) * 180.0 / Math.PI;
    }

    public static double Clamp(double v, double lo, double hi)
        => v < lo ? lo : (v > hi ? hi : v);

    public static float Clamp(float v, float lo, float hi)
        => v < lo ? lo : (v > hi ? hi : v);
}

/// <summary>最优种子布局（Sloane 球面覆盖最优表）。</summary>
public static class Seeds
{
    /// <summary>五边形双锥体：两极 + 赤道 5 等分（7 点最优，覆盖半径 51.03°）。</summary>
    public static SVec3[] Seven()
    {
        var s = new List<SVec3> { SphereMath.LatLon(90, 0), SphereMath.LatLon(-90, 0) };
        for (int i = 0; i < 5; i++) s.Add(SphereMath.LatLon(0, i * 72));
        return s.ToArray();
    }

    /// <summary>立方体顶点：±35.264° 各 4（8 点防降落经典布局）。</summary>
    public static SVec3[] Eight()
    {
        var s = new List<SVec3>();
        foreach (var lat in new[] { 35.26438968, -35.26438968 })
            foreach (var lon in new[] { 45, 135, 225, 315 })
                s.Add(SphereMath.LatLon(lat, lon));
        return s.ToArray();
    }

    /// <summary>
    /// 20 盾布局 = 社区全球蓝图校准布局（0.10.29 全球20盾+信号塔，实测定标）：
    /// 纬圈 {0°, ±20.9°, ±58.9°}，每圈 4 盾（经度 90° 等分），
    /// 0° 圈与 ±20.9 圈交错 47.1°（≈45°）。
    /// 与游戏 area 分层结构（seg 200/160/120）完全兼容——±58.9° 圈正好落在 seg=120 层。
    /// </summary>
    public static SVec3[] Twenty()
    {
        var list = new List<SVec3>();
        // 纬圈 0°：经度 13.2° 起点，90° 等分
        for (int k = 0; k < 4; k++)
            list.Add(SphereMath.LatLon(0.0, 13.2 + 90.0 * k));
        // ±20.9°：经度 60.3° 起点
        for (int k = 0; k < 4; k++)
        {
            list.Add(SphereMath.LatLon(20.9, 60.3 + 90.0 * k));
            list.Add(SphereMath.LatLon(-20.9, 60.3 + 90.0 * k));
        }
        // ±58.9°：经度 13.2° 起点
        for (int k = 0; k < 4; k++)
        {
            list.Add(SphereMath.LatLon(58.9, 13.2 + 90.0 * k));
            list.Add(SphereMath.LatLon(-58.9, 13.2 + 90.0 * k));
        }
        return list.ToArray();
    }
}

/// <summary>
/// 3D 空间分桶索引：把单位球面上的点按 xyz 立方体网格分桶，支持半径范围查询。
/// 与 scipy cKDTree 等价（3D 欧氏距离精确判定），无经纬矩形近似的极区/高纬失真。
/// <para>
/// ⚠️ 2026-12-13 性能重构：原实现用 <c>List&lt;int&gt;[,,]</c> 稀疏桶 + 过宽对角线膨胀
/// （<c>cell * 1.732</c>，半径 38° 时几乎等于全球扫）导致 26 万候选场景逐点退化成长时间扫。
/// 现改为 CSR 连续存储（cellStart + 连续 SoA 坐标）+ 精确格子 AABB 剔除与全包含捷径，
/// 判定口径（3D 弦长平方 `&lt;=`）与原实现逐点一致。
/// </para>
/// <para>
/// 同时保留 <c>*BruteForce</c> 系列纯线性扫描方法，作为空间索引的独立对比验证基准
/// （见 <c>tests/SolverTest</c> 场景 19/20 与 <c>SOLVER_DEBUG=1</c>）。
/// </para>
/// </summary>
public sealed class SphereBucketIndex
{
    /// <summary>非空桶元数据：连续区间 + 最小原始下标 + 包围球（供覆盖追踪器做分支定界上界）。</summary>
    internal readonly struct CellMeta
    {
        public readonly int Start;
        public readonly int End;
        public readonly int MinOrigIdx;
        public readonly float Cx;
        public readonly float Cy;
        public readonly float Cz;
        public readonly float Radius;

        public CellMeta(int start, int end, int minOrigIdx, float cx, float cy, float cz, float radius)
        {
            Start = start;
            End = end;
            MinOrigIdx = minOrigIdx;
            Cx = cx;
            Cy = cy;
            Cz = cz;
            Radius = radius;
        }
    }

    /// <summary>格子边界外扩量：保守处理 float 舍入（宁可多测一个点，绝不漏点）。</summary>
    internal const float CellEps = 1e-4f;

    /// <summary>全包含捷径的相对安全余量（float 逐点判定与 double 包围盒判定的舍入差）。</summary>
    private const double ShrinkEps = 1e-6;

    private readonly int _n;            // 每维桶数
    private readonly float _cell;       // 每维格子边长 = 2/n
    private readonly SVec3[] _points;   // 原始顺序（暴力方法与分区弦长数组共用）
    private readonly int[] _cellStart;  // 长度 n^3+1（CSR 前缀和）
    private readonly int[] _origIdx;    // CSR 重排后的原始下标
    private readonly float[] _px, _py, _pz;
    private readonly float[]? _sortedZoneChordSq;   // 按 CSR 重排的变半径禁区弦长平方
    private readonly float[]? _cellMaxZoneChordSq;  // 每个桶内最大禁区弦长平方（整桶剔除用）

    /// <summary>所有非空桶元数据（按桶序）。供覆盖追踪器复用，避免重复建索引。</summary>
    internal CellMeta[] NonEmptyCells = Array.Empty<CellMeta>();

    public SphereBucketIndex(SVec3[] points, int n = 16) : this(points, null, n) { }

    /// <summary>带变半径禁区半径的构造（半径数组与 points 下标一一对应，按桶重排后可整桶剔除）。</summary>
    public SphereBucketIndex(SVec3[] points, float[]? zoneChordSq, int n = 16)
    {
        if (points == null) throw new ArgumentNullException(nameof(points));
        if (zoneChordSq != null && zoneChordSq.Length != points.Length)
            throw new ArgumentException("zoneChordSq 长度必须与 points 一致", nameof(zoneChordSq));
        _n = n < 1 ? 1 : n;
        _cell = 2.0f / _n;
        _points = points;
        int cellCount = _n * _n * _n;
        _cellStart = new int[cellCount + 1];

        // 1) 计数 → 2) 前缀和 → 3) 按桶序重排（CSR，连续内存，无 List 对象）
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            _cellStart[CellId(BucketOf(p.X), BucketOf(p.Y), BucketOf(p.Z)) + 1]++;
        }
        for (int c = 0; c < cellCount; c++) _cellStart[c + 1] += _cellStart[c];

        _origIdx = new int[points.Length];
        _px = new float[points.Length];
        _py = new float[points.Length];
        _pz = new float[points.Length];
        if (zoneChordSq != null)
        {
            _sortedZoneChordSq = new float[points.Length];
            _cellMaxZoneChordSq = new float[cellCount];
        }

        var cursor = new int[cellCount];
        Array.Copy(_cellStart, cursor, cellCount);
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            int c = CellId(BucketOf(p.X), BucketOf(p.Y), BucketOf(p.Z));
            int k = cursor[c]++;
            _origIdx[k] = i;
            _px[k] = p.X;
            _py[k] = p.Y;
            _pz[k] = p.Z;
            if (_sortedZoneChordSq != null)
            {
                float z2 = zoneChordSq![i];
                _sortedZoneChordSq[k] = z2;
                if (z2 > _cellMaxZoneChordSq![c]) _cellMaxZoneChordSq[c] = z2;
            }
        }

        BuildCellMeta();
    }

    /// <summary>CSR 桶号（x,y,z 三维小桶 → 线性下标）。</summary>
    private int CellId(int x, int y, int z) => (x * _n + y) * _n + z;

    private int BucketOf(float v)
    {
        int b = (int)((v + 1.0f) * 0.5f * _n);
        return b < 0 ? 0 : (b >= _n ? _n - 1 : b);
    }

    /// <summary>CSR 重排后的原始下标（供分支定界展开桶内候选）。</summary>
    internal int OrigIndexAt(int sortedPos) => _origIdx[sortedPos];

    /// <summary>格子 AABB 下界（外扩 CellEps）。</summary>
    private float Lo(int b) => -1.0f + b * _cell - CellEps;

    /// <summary>格子 AABB 上界（外扩 CellEps）。</summary>
    private float Hi(int b) => -1.0f + (b + 1) * _cell + CellEps;

    /// <summary>某轴到区间 [lo,hi] 的最小/最大距离平方（double，避免舍入误剔）。</summary>
    private static void AxisDist(float c, float lo, float hi, out double minSq, out double maxSq)
    {
        double dMin, dMax;
        if (c < lo) { dMin = lo - c; dMax = hi - c; }
        else if (c > hi) { dMin = c - hi; dMax = c - lo; }
        else { dMin = 0.0; dMax = Math.Max(c - lo, hi - c); }
        minSq = dMin * dMin;
        maxSq = dMax * dMax;
    }

    /// <summary>构建非空桶元数据（含包围球），失败即说明 CSR 与桶号不一致。</summary>
    private void BuildCellMeta()
    {
        int cellCount = _n * _n * _n;
        int nonEmpty = 0;
        for (int c = 0; c < cellCount; c++) if (_cellStart[c + 1] > _cellStart[c]) nonEmpty++;

        var metas = new CellMeta[nonEmpty];
        int mi = 0;
        for (int c = 0; c < cellCount; c++)
        {
            int start = _cellStart[c];
            int end = _cellStart[c + 1];
            if (end <= start) continue;

            double sx = 0.0, sy = 0.0, sz = 0.0;
            int minIdx = int.MaxValue;
            for (int k = start; k < end; k++)
            {
                sx += _px[k];
                sy += _py[k];
                sz += _pz[k];
                if (_origIdx[k] < minIdx) minIdx = _origIdx[k];
            }
            double cnt = end - start;
            float cx = (float)(sx / cnt);
            float cy = (float)(sy / cnt);
            float cz = (float)(sz / cnt);

            double maxSq = 0.0;
            for (int k = start; k < end; k++)
            {
                double dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                double d2 = dx * dx + dy * dy + dz * dz;
                if (d2 > maxSq) maxSq = d2;
            }
            metas[mi++] = new CellMeta(start, end, minIdx, cx, cy, cz, (float)Math.Sqrt(maxSq) + CellEps);
        }
        NonEmptyCells = metas;
    }

    /// <summary>返回中心点角距离 &lt;= radiusDeg 的所有点索引（3D 弦长精确判定）。</summary>
    public List<int> Query(SVec3 center, double radiusDeg)
    {
        var result = new List<int>();
        QueryInto(center, radiusDeg, result);
        return result;
    }

    /// <summary>零分配变体：结果追加到调用方提供的列表（调用方负责 Clear/复用）。
    /// 高频场景（如为每个候选点查覆盖采样）必须用本方法，避免海量临时 List 引发 GC/OOM。</summary>
    public void QueryInto(SVec3 center, double radiusDeg, List<int> result)
    {
        float r = SphereMath.ChordOf(radiusDeg);
        float r2 = r * r;
        if (r2 <= 0f) return;
        double r2d = r2;
        double r2loose = r2d * (1.0 + ShrinkEps);   // 剔除阈值（宽松，不漏点）
        double r2tight = r2d * (1.0 - ShrinkEps);   // 全包含阈值（严格，不误纳）

        float pad = r + 2.0f * CellEps;
        int x0 = BucketOf(center.X - pad), x1 = BucketOf(center.X + pad);
        int y0 = BucketOf(center.Y - pad), y1 = BucketOf(center.Y + pad);
        int z0 = BucketOf(center.Z - pad), z1 = BucketOf(center.Z + pad);
        float cx = center.X, cy = center.Y, cz = center.Z;

        for (int x = x0; x <= x1; x++)
        {
            float xlo = Lo(x), xhi = Hi(x);
            AxisDist(cx, xlo, xhi, out double xMin, out double xMax);
            for (int y = y0; y <= y1; y++)
            {
                AxisDist(cy, Lo(y), Hi(y), out double yMin, out double yMax);
                double minXY = xMin + yMin;
                if (minXY > r2loose) continue;
                double maxXY = xMax + yMax;
                for (int z = z0; z <= z1; z++)
                {
                    int c = CellId(x, y, z);
                    int start = _cellStart[c];
                    int end = _cellStart[c + 1];
                    if (end <= start) continue;

                    AxisDist(cz, Lo(z), Hi(z), out double zMin, out double zMax);
                    if (minXY + zMin > r2loose) continue;

                    if (maxXY + zMax < r2tight)
                    {
                        // 整桶都在半径内：直接批量追加（免逐点测距）
                        for (int k = start; k < end; k++) result.Add(_origIdx[k]);
                        continue;
                    }
                    for (int k = start; k < end; k++)
                    {
                        float dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                        if (dx * dx + dy * dy + dz * dz <= r2) result.Add(_origIdx[k]);
                    }
                }
            }
        }
    }

    /// <summary>零分配存在性查询：中心点角距离 &lt;= radiusDeg 内是否有任一点。</summary>
    public bool AnyHit(SVec3 center, double radiusDeg)
    {
        float r = SphereMath.ChordOf(radiusDeg);
        float r2 = r * r;
        if (r2 <= 0f) return false;
        double r2d = r2;
        double r2loose = r2d * (1.0 + ShrinkEps);
        double r2tight = r2d * (1.0 - ShrinkEps);

        float pad = r + 2.0f * CellEps;
        int x0 = BucketOf(center.X - pad), x1 = BucketOf(center.X + pad);
        int y0 = BucketOf(center.Y - pad), y1 = BucketOf(center.Y + pad);
        int z0 = BucketOf(center.Z - pad), z1 = BucketOf(center.Z + pad);
        float cx = center.X, cy = center.Y, cz = center.Z;

        for (int x = x0; x <= x1; x++)
        {
            AxisDist(cx, Lo(x), Hi(x), out double xMin, out double xMax);
            for (int y = y0; y <= y1; y++)
            {
                AxisDist(cy, Lo(y), Hi(y), out double yMin, out double yMax);
                double minXY = xMin + yMin;
                if (minXY > r2loose) continue;
                double maxXY = xMax + yMax;
                for (int z = z0; z <= z1; z++)
                {
                    int c = CellId(x, y, z);
                    int start = _cellStart[c];
                    int end = _cellStart[c + 1];
                    if (end <= start) continue;

                    AxisDist(cz, Lo(z), Hi(z), out double zMin, out double zMax);
                    if (minXY + zMin > r2loose) continue;
                    // 整桶都在半径内 → 必命中（该桶非空）
                    if (maxXY + zMax < r2tight) return true;

                    for (int k = start; k < end; k++)
                    {
                        float dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                        if (dx * dx + dy * dy + dz * dz <= r2) return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>零分配变半径禁区查询：按最大半径定桶范围，逐点用各自半径平方判定（提前退出）。
    /// zoneChordSq 与构造索引时的 _points 下标一一对应。</summary>
    public bool AnyZoneHit(SVec3 center, double maxRadiusDeg, float[] zoneChordSq)
    {
        if (zoneChordSq == null) throw new ArgumentNullException(nameof(zoneChordSq));
        if (zoneChordSq.Length != _points.Length)
            throw new ArgumentException("zoneChordSq 长度必须与构造索引时的 points 一致", nameof(zoneChordSq));

        float r = SphereMath.ChordOf(maxRadiusDeg);
        if (r <= 0f) return false;
        float pad = r + 2.0f * CellEps;
        double r2loose = (double)r * r * (1.0 + ShrinkEps);

        int x0 = BucketOf(center.X - pad), x1 = BucketOf(center.X + pad);
        int y0 = BucketOf(center.Y - pad), y1 = BucketOf(center.Y + pad);
        int z0 = BucketOf(center.Z - pad), z1 = BucketOf(center.Z + pad);
        float cx = center.X, cy = center.Y, cz = center.Z;

        for (int x = x0; x <= x1; x++)
        {
            AxisDist(cx, Lo(x), Hi(x), out double xMin, out _);
            for (int y = y0; y <= y1; y++)
            {
                AxisDist(cy, Lo(y), Hi(y), out double yMin, out _);
                double minXY = xMin + yMin;
                if (minXY > r2loose) continue;
                for (int z = z0; z <= z1; z++)
                {
                    int c = CellId(x, y, z);
                    int start = _cellStart[c];
                    int end = _cellStart[c + 1];
                    if (end <= start) continue;
                    AxisDist(cz, Lo(z), Hi(z), out double zMin, out _);
                    double minSq = minXY + zMin;
                    if (minSq > r2loose) continue;
                    // 桶内最大禁区半径仍够不到 → 整桶跳过
                    if (_cellMaxZoneChordSq != null && minSq > _cellMaxZoneChordSq[c]) continue;

                    for (int k = start; k < end; k++)
                    {
                        float dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                        if (dx * dx + dy * dy + dz * dz <= zoneChordSq[_origIdx[k]]) return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>变半径禁区查询（半径数组在构造索引时已随桶重排，免随机访问）。</summary>
    public bool AnyZoneHit(SVec3 center, double maxRadiusDeg)
    {
        if (_sortedZoneChordSq == null)
            throw new InvalidOperationException("本索引未携带变半径禁区半径，请改用带 zoneChordSq 的构造或三参重载。");

        float r = SphereMath.ChordOf(maxRadiusDeg);
        if (r <= 0f) return false;
        float pad = r + 2.0f * CellEps;
        double r2loose = (double)r * r * (1.0 + ShrinkEps);

        int x0 = BucketOf(center.X - pad), x1 = BucketOf(center.X + pad);
        int y0 = BucketOf(center.Y - pad), y1 = BucketOf(center.Y + pad);
        int z0 = BucketOf(center.Z - pad), z1 = BucketOf(center.Z + pad);
        float cx = center.X, cy = center.Y, cz = center.Z;

        for (int x = x0; x <= x1; x++)
        {
            AxisDist(cx, Lo(x), Hi(x), out double xMin, out _);
            for (int y = y0; y <= y1; y++)
            {
                AxisDist(cy, Lo(y), Hi(y), out double yMin, out _);
                double minXY = xMin + yMin;
                if (minXY > r2loose) continue;
                for (int z = z0; z <= z1; z++)
                {
                    int c = CellId(x, y, z);
                    int start = _cellStart[c];
                    int end = _cellStart[c + 1];
                    if (end <= start) continue;
                    AxisDist(cz, Lo(z), Hi(z), out double zMin, out _);
                    double minSq = minXY + zMin;
                    if (minSq > r2loose) continue;
                    if (_cellMaxZoneChordSq != null && minSq > _cellMaxZoneChordSq[c]) continue;

                    for (int k = start; k < end; k++)
                    {
                        float dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                        if (dx * dx + dy * dy + dz * dz <= _sortedZoneChordSq[k]) return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>半径内最近点下标（零分配；距离相同取较小原始下标，保证确定性）。无则 -1。</summary>
    public int FindNearest(SVec3 center, double maxRadiusDeg)
    {
        float r = SphereMath.ChordOf(maxRadiusDeg);
        float r2 = r * r;
        if (r2 <= 0f) return -1;
        double r2loose = (double)r2 * (1.0 + ShrinkEps);

        float pad = r + 2.0f * CellEps;
        int x0 = BucketOf(center.X - pad), x1 = BucketOf(center.X + pad);
        int y0 = BucketOf(center.Y - pad), y1 = BucketOf(center.Y + pad);
        int z0 = BucketOf(center.Z - pad), z1 = BucketOf(center.Z + pad);
        float cx = center.X, cy = center.Y, cz = center.Z;

        int best = -1;
        float bestD2 = float.MaxValue;
        for (int x = x0; x <= x1; x++)
        {
            AxisDist(cx, Lo(x), Hi(x), out double xMin, out _);
            for (int y = y0; y <= y1; y++)
            {
                AxisDist(cy, Lo(y), Hi(y), out double yMin, out _);
                double minXY = xMin + yMin;
                if (minXY > r2loose) continue;
                for (int z = z0; z <= z1; z++)
                {
                    int c = CellId(x, y, z);
                    int start = _cellStart[c];
                    int end = _cellStart[c + 1];
                    if (end <= start) continue;
                    AxisDist(cz, Lo(z), Hi(z), out double zMin, out _);
                    if (minXY + zMin > r2loose) continue;

                    for (int k = start; k < end; k++)
                    {
                        float dx = _px[k] - cx, dy = _py[k] - cy, dz = _pz[k] - cz;
                        float d2 = dx * dx + dy * dy + dz * dz;
                        if (d2 > r2) continue;
                        if (d2 < bestD2 || (d2 == bestD2 && _origIdx[k] < best))
                        {
                            bestD2 = d2;
                            best = _origIdx[k];
                        }
                    }
                }
            }
        }
        return best;
    }

    /// <summary>暴力参照（低速）：线性扫描全部点，结果按原始下标升序。用于对比验证空间索引。</summary>
    public List<int> QueryBruteForce(SVec3 center, double radiusDeg)
    {
        var result = new List<int>();
        float r = SphereMath.ChordOf(radiusDeg);
        float r2 = r * r;
        for (int i = 0; i < _points.Length; i++)
            if (SVec3.DistanceSquared(_points[i], center) <= r2) result.Add(i);
        return result;
    }

    /// <summary>暴力参照（低速）：线性扫描是否存在命中点。</summary>
    public bool AnyHitBruteForce(SVec3 center, double radiusDeg)
    {
        float r = SphereMath.ChordOf(radiusDeg);
        float r2 = r * r;
        for (int i = 0; i < _points.Length; i++)
            if (SVec3.DistanceSquared(_points[i], center) <= r2) return true;
        return false;
    }

    /// <summary>暴力参照（低速）：线性扫描变半径禁区。</summary>
    public bool AnyZoneHitBruteForce(SVec3 center, float[] zoneChordSq)
    {
        if (zoneChordSq == null) throw new ArgumentNullException(nameof(zoneChordSq));
        if (zoneChordSq.Length != _points.Length)
            throw new ArgumentException("zoneChordSq 长度必须与构造索引时的 points 一致", nameof(zoneChordSq));
        for (int i = 0; i < _points.Length; i++)
            if (SVec3.DistanceSquared(_points[i], center) <= zoneChordSq[i]) return true;
        return false;
    }

    /// <summary>暴力参照（低速）：线性扫描最近点（距离相同取较小下标）。</summary>
    public int FindNearestBruteForce(SVec3 center, double maxRadiusDeg)
    {
        float r = SphereMath.ChordOf(maxRadiusDeg);
        float r2 = r * r;
        int best = -1;
        float bestD2 = float.MaxValue;
        for (int i = 0; i < _points.Length; i++)
        {
            float d2 = SVec3.DistanceSquared(_points[i], center);
            if (d2 > r2) continue;
            if (d2 < bestD2) { bestD2 = d2; best = i; }
        }
        return best;
    }
}
