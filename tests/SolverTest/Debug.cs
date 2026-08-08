using System;

using DSP.ShieldPlanner.Solver;

// 桶查询 vs 暴力扫描的精确对比调试
class Debug_Disabled
{
    public static void DebugMain()
    {
        var samples = SphereMath.FibSphere(20000);
        var bucket = new SphereBucketIndex(samples, 3);
        var alpha = 52.0;
        var tests = new[]
        {
            SphereMath.LatLon(90, 0),     // 北极
            SphereMath.LatLon(0, 0),      // 赤道 0°
            SphereMath.LatLon(0, 180),    // 赤道 180°
            SphereMath.LatLon(-30, 270),  // 南半球
            SphereMath.LatLon(0, 359.5),  // 经度边界
            SphereMath.LatLon(89.5, 100), // 极区附近
        };
        foreach (var c in tests)
        {
            var q = bucket.Query(c, alpha);
            // 暴力
            int brute = 0;
            float thresh = SphereMath.ChordOf(alpha);
            foreach (var s in samples)
                if (SVec3.DistanceSquared(s, c) <= thresh * thresh) brute++;
            var (lat, lon) = SphereMath.ToLatLon(c);
            Console.WriteLine($"({lat:F1},{lon:F1}): 桶={q.Count} 暴力={brute} {(q.Count == brute ? "OK" : "MISMATCH")}");
        }
    }
}
