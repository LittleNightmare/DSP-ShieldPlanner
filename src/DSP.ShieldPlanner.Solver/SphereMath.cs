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
/// </summary>
public sealed class SphereBucketIndex
{
    private readonly int _n;            // 每维桶数
    private readonly List<int>[,,] _bins;
    private readonly SVec3[] _points;

    public SphereBucketIndex(SVec3[] points, int n = 16)
    {
        _n = n;
        _points = points;
        _bins = new List<int>[n, n, n];
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            int x = BucketOf(p.X);
            int y = BucketOf(p.Y);
            int z = BucketOf(p.Z);
            (_bins[x, y, z] ??= new List<int>()).Add(i);
        }
    }

    private int BucketOf(float v)
    {
        int b = (int)((v + 1.0f) * 0.5f * _n);
        return b < 0 ? 0 : (b >= _n ? _n - 1 : b);
    }

    /// <summary>返回中心点角距离 &lt;= radiusDeg 的所有点索引（3D 弦长精确判定）。</summary>
    public List<int> Query(SVec3 center, double radiusDeg)
    {
        var result = new List<int>();
        QueryInto(center, radiusDeg, result);
        return result;
    }

    /// <summary>零分配存在性查询：中心点角距离 &lt;= radiusDeg 内是否有任一点。</summary>
    public bool AnyHit(SVec3 center, double radiusDeg)
    {
        float r = SphereMath.ChordOf(radiusDeg);
        float cell = 2.0f / _n;
        float diag = cell * 1.7320508f;
        int x0 = BucketOf(center.X - r - diag), x1 = BucketOf(center.X + r + diag);
        int y0 = BucketOf(center.Y - r - diag), y1 = BucketOf(center.Y + r + diag);
        int z0 = BucketOf(center.Z - r - diag), z1 = BucketOf(center.Z + r + diag);
        float r2 = r * r;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    var bin = _bins[x, y, z];
                    if (bin == null) continue;
                    foreach (int idx in bin)
                        if (SVec3.DistanceSquared(_points[idx], center) <= r2) return true;
                }
        return false;
    }

    /// <summary>零分配变半径禁区查询：按最大半径定桶范围，逐点用各自半径平方判定（提前退出）。
    /// zoneChordSq 与构造索引时的 _points 下标一一对应。</summary>
    public bool AnyZoneHit(SVec3 center, double maxRadiusDeg, float[] zoneChordSq)
    {
        float r = SphereMath.ChordOf(maxRadiusDeg);
        float cell = 2.0f / _n;
        float diag = cell * 1.7320508f;
        int x0 = BucketOf(center.X - r - diag), x1 = BucketOf(center.X + r + diag);
        int y0 = BucketOf(center.Y - r - diag), y1 = BucketOf(center.Y + r + diag);
        int z0 = BucketOf(center.Z - r - diag), z1 = BucketOf(center.Z + r + diag);
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    var bin = _bins[x, y, z];
                    if (bin == null) continue;
                    foreach (int idx in bin)
                        if (SVec3.DistanceSquared(_points[idx], center) <= zoneChordSq[idx]) return true;
                }
        return false;
    }

    /// <summary>零分配变体：结果追加到调用方提供的列表（调用方负责 Clear/复用）。
    /// 高频场景（如为每个候选点查覆盖采样）必须用本方法，避免海量临时 List 引发 GC/OOM。</summary>
    public void QueryInto(SVec3 center, double radiusDeg, List<int> result)
    {
        float r = SphereMath.ChordOf(radiusDeg);
        float cell = 2.0f / _n;
        float diag = cell * 1.7320508f;   // 桶对角线（保证不漏桶）
        float lo = -r - diag;
        float hi = r + diag;
        int x0 = BucketOf(center.X + lo), x1 = BucketOf(center.X + hi);
        int y0 = BucketOf(center.Y + lo), y1 = BucketOf(center.Y + hi);
        int z0 = BucketOf(center.Z + lo), z1 = BucketOf(center.Z + hi);
        float r2 = r * r;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    var bin = _bins[x, y, z];
                    if (bin == null) continue;
                    foreach (int idx in bin)
                    {
                        if (SVec3.DistanceSquared(_points[idx], center) <= r2)
                            result.Add(idx);
                    }
                }
    }
}
