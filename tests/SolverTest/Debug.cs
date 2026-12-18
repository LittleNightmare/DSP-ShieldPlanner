using System;
using System.Collections.Generic;
using System.Diagnostics;

using DSP.ShieldPlanner.Solver;

// 空间分桶索引（SphereBucketIndex）vs 暴力扫描（*BruteForce）的全面一致性验证
class Debug_Disabled
{
    public static void DebugMain()
    {
        bool ok = RunBucketParityChecks(verbose: true, out string summary);
        Console.WriteLine(ok ? $"[OK] {summary}" : $"[MISMATCH] {summary}");
        if (!ok) Environment.Exit(1);
    }

    /// <summary>
    /// 全面校验 SphereBucketIndex（Query / QueryInto / AnyHit / AnyZoneHit 双重载 / FindNearest）
    /// 与 *BruteForce 的逐点一致性，覆盖多种桶分辨率、查询半径与球面边界点。
    /// </summary>
    public static bool RunBucketParityChecks(bool verbose, out string summary)
    {
        var sw = Stopwatch.StartNew();
        int[] bucketNs = { 3, 8, 16, 24 };
        double[] radii = { 0.5, 3.0, 12.0, 38.05, 52.0 };

        int totalChecks = 0;
        int mismatches = 0;
        int anyHitTrue = 0, anyHitFalse = 0;
        int zoneHitTrue = 0, zoneHitFalse = 0;

        void Fail(string msg)
        {
            mismatches++;
            if (verbose && mismatches <= 20)
                Console.WriteLine($"  [MISMATCH #{mismatches}] {msg}");
        }

        // 构造边界与代表性查询中心（极点、赤道、0°/180°/359.5° 经度边界、坐标轴与随机点）
        var samples = SphereMath.FibSphere(20000);
        var testCenters = BuildTestCenters(samples);

        // ── 1) 20,000 Fibonacci 采样点：Query / QueryInto / AnyHit / FindNearest ──
        var denseBuckets = new SphereBucketIndex[bucketNs.Length];
        for (int ni = 0; ni < bucketNs.Length; ni++)
            denseBuckets[ni] = new SphereBucketIndex(samples, bucketNs[ni]);

        var reusable = new List<int>(4096);
        foreach (double r in radii)
        {
            foreach (var c in testCenters)
            {
                var bfQuery = denseBuckets[0].QueryBruteForce(c, r);
                bool bfAny = denseBuckets[0].AnyHitBruteForce(c, r);
                int bfNear = denseBuckets[0].FindNearestBruteForce(c, r);

                if (bfAny != (bfQuery.Count > 0) || (bfNear >= 0) != bfAny)
                    Fail($"暴力基准自洽失败 r={r} c={Fmt(c)} q={bfQuery.Count} any={bfAny} near={bfNear}");

                for (int ni = 0; ni < bucketNs.Length; ni++)
                {
                    int n = bucketNs[ni];
                    var idx = denseBuckets[ni];

                    var q = idx.Query(c, r);
                    totalChecks++;
                    if (!SameIndexSet(q, bfQuery))
                        Fail($"Dense Query n={n} r={r} c={Fmt(c)}: bucket={q.Count} brute={bfQuery.Count}");

                    reusable.Clear();
                    idx.QueryInto(c, r, reusable);
                    totalChecks++;
                    if (!SameIndexSet(reusable, bfQuery))
                        Fail($"Dense QueryInto n={n} r={r} c={Fmt(c)}: bucket={reusable.Count} brute={bfQuery.Count}");

                    bool any = idx.AnyHit(c, r);
                    totalChecks++;
                    if (any) anyHitTrue++; else anyHitFalse++;
                    if (any != bfAny)
                        Fail($"Dense AnyHit n={n} r={r} c={Fmt(c)}: bucket={any} brute={bfAny}");

                    int near = idx.FindNearest(c, r);
                    totalChecks++;
                    if (near != bfNear)
                        Fail($"Dense FindNearest n={n} r={r} c={Fmt(c)}: bucket={near} brute={bfNear}");
                }
            }
        }
        if (verbose)
            Console.WriteLine($"  [1/3] 20k 采样 Query/QueryInto/AnyHit/FindNearest: n={{3,8,16,24}}×r={{0.5..52}}×{testCenters.Length}点 累计异常={mismatches}");

        // ── 2) 稀疏 + 等距/重复点数据集：验证 FindNearest 平局确定性与大半径未命中分支 ──
        var sparsePts = BuildSparseAndTiePoints();
        var sparseBuckets = new SphereBucketIndex[bucketNs.Length];
        for (int ni = 0; ni < bucketNs.Length; ni++)
            sparseBuckets[ni] = new SphereBucketIndex(sparsePts, bucketNs[ni]);

        foreach (double r in radii)
        {
            foreach (var c in testCenters)
            {
                var bfQuery = sparseBuckets[0].QueryBruteForce(c, r);
                bool bfAny = sparseBuckets[0].AnyHitBruteForce(c, r);
                int bfNear = sparseBuckets[0].FindNearestBruteForce(c, r);

                for (int ni = 0; ni < bucketNs.Length; ni++)
                {
                    int n = bucketNs[ni];
                    var idx = sparseBuckets[ni];

                    var q = idx.Query(c, r);
                    totalChecks++;
                    if (!SameIndexSet(q, bfQuery))
                        Fail($"Sparse Query n={n} r={r} c={Fmt(c)}: bucket={q.Count} brute={bfQuery.Count}");

                    bool any = idx.AnyHit(c, r);
                    totalChecks++;
                    if (any) anyHitTrue++; else anyHitFalse++;
                    if (any != bfAny)
                        Fail($"Sparse AnyHit n={n} r={r} c={Fmt(c)}: bucket={any} brute={bfAny}");

                    int near = idx.FindNearest(c, r);
                    totalChecks++;
                    if (near != bfNear)
                        Fail($"Sparse FindNearest(tie) n={n} r={r} c={Fmt(c)}: bucket={near} brute={bfNear}");
                }
            }
        }
        if (verbose)
            Console.WriteLine($"  [2/3] 稀疏+平局点 Query/AnyHit/FindNearest: 累计异常={mismatches} (AnyHit T={anyHitTrue}/F={anyHitFalse})");

        // ── 3) 变半径禁区 AnyZoneHit（三参重载 + 二参预排重载）：小禁区组 & 宽半径组 ──
        VerifyZoneSuite("小半径禁区(0.3°~5.0°)", 1500, 0.3, 5.0, seed: 20261, bucketNs, testCenters,
            ref totalChecks, ref zoneHitTrue, ref zoneHitFalse, Fail);
        VerifyZoneSuite("宽半径禁区(0.5°~52.0°)", 200, 0.5, 52.0, seed: 20262, bucketNs, testCenters,
            ref totalChecks, ref zoneHitTrue, ref zoneHitFalse, Fail);

        if (verbose)
            Console.WriteLine($"  [3/3] 变半径禁区 AnyZoneHit(双重载): 累计异常={mismatches} (ZoneHit T={zoneHitTrue}/F={zoneHitFalse})");

        sw.Stop();
        summary = $"分桶校验 {totalChecks} 次检查, 异常={mismatches}, " +
                  $"AnyHit(T={anyHitTrue}/F={anyHitFalse}), ZoneHit(T={zoneHitTrue}/F={zoneHitFalse}), 耗时={sw.ElapsedMilliseconds}ms";
        return mismatches == 0;
    }

    private static void VerifyZoneSuite(
        string label, int count, double minDeg, double maxDeg, int seed,
        int[] bucketNs, SVec3[] baseCenters,
        ref int totalChecks, ref int zoneHitTrue, ref int zoneHitFalse, Action<string> fail)
    {
        var rnd = new Random(seed);
        var zoneDirs = new List<SVec3>(count + 6);
        var zoneDegs = new List<double>(count + 6);

        // 注入球面关键边界禁区（两极、赤道 0°/180°/359.5°、中纬）
        var anchorSpec = new (double lat, double lon, double deg)[]
        {
            (90.0, 0.0, minDeg),
            (-90.0, 0.0, Math.Min(3.0, maxDeg)),
            (0.0, 0.0, Math.Min(12.0, maxDeg)),
            (0.0, 180.0, minDeg + 0.2),
            (0.0, 359.5, Math.Min(3.0, maxDeg)),
            (35.0, 210.0, maxDeg),
        };
        foreach (var (lat, lon, deg) in anchorSpec)
        {
            zoneDirs.Add(SphereMath.LatLon(lat, lon));
            zoneDegs.Add(deg);
        }
        for (int i = 0; i < count; i++)
        {
            double lat = rnd.NextDouble() * 180.0 - 90.0;
            double lon = rnd.NextDouble() * 360.0;
            double deg = minDeg + rnd.NextDouble() * (maxDeg - minDeg);
            zoneDirs.Add(SphereMath.LatLon(lat, lon));
            zoneDegs.Add(deg);
        }

        var dirsArr = zoneDirs.ToArray();
        var chordSq = new float[dirsArr.Length];
        double actualMaxDeg = 0.0;
        for (int i = 0; i < dirsArr.Length; i++)
        {
            float ch = SphereMath.ChordOf(zoneDegs[i]);
            chordSq[i] = ch * ch;
            if (zoneDegs[i] > actualMaxDeg) actualMaxDeg = zoneDegs[i];
        }

        // 查询点：基础边界点 + 禁区边界内外 ±0.02° 临界点 + 120 随机点
        var queries = new List<SVec3>(baseCenters);
        for (int i = 0; i < anchorSpec.Length; i++)
        {
            var center = dirsArr[i];
            double deg = zoneDegs[i];
            queries.Add(SphereMath.LatLonDir(Math.Max(0.01, deg - 0.02), 37.0, center));
            queries.Add(SphereMath.LatLonDir(deg + 0.02, 143.0, center));
        }
        for (int i = 0; i < 120; i++)
            queries.Add(SphereMath.LatLon(rnd.NextDouble() * 180.0 - 90.0, rnd.NextDouble() * 360.0));

        var refIdx = new SphereBucketIndex(dirsArr, bucketNs[0]);
        var expected = new bool[queries.Count];
        for (int qi = 0; qi < queries.Count; qi++)
            expected[qi] = refIdx.AnyZoneHitBruteForce(queries[qi], chordSq);

        foreach (int n in bucketNs)
        {
            var plainIdx = new SphereBucketIndex(dirsArr, n);
            var sortedIdx = new SphereBucketIndex(dirsArr, chordSq, n);

            for (int qi = 0; qi < queries.Count; qi++)
            {
                var q = queries[qi];
                bool exp = expected[qi];

                bool h3Plain = plainIdx.AnyZoneHit(q, actualMaxDeg, chordSq);
                totalChecks++;
                if (h3Plain) zoneHitTrue++; else zoneHitFalse++;
                if (h3Plain != exp)
                    fail($"{label} AnyZoneHit(3参/无预排) n={n} q={Fmt(q)}: bucket={h3Plain} brute={exp}");

                bool h2Sorted = sortedIdx.AnyZoneHit(q, actualMaxDeg);
                totalChecks++;
                if (h2Sorted != exp)
                    fail($"{label} AnyZoneHit(2参/预排) n={n} q={Fmt(q)}: bucket={h2Sorted} brute={exp}");

                bool h3Sorted = sortedIdx.AnyZoneHit(q, actualMaxDeg, chordSq);
                totalChecks++;
                if (h3Sorted != exp)
                    fail($"{label} AnyZoneHit(3参/预排) n={n} q={Fmt(q)}: bucket={h3Sorted} brute={exp}");
            }
        }
    }

    private static SVec3[] BuildTestCenters(SVec3[] samples)
    {
        var list = new List<SVec3>
        {
            SphereMath.LatLon(90, 0),       // 北极
            SphereMath.LatLon(-90, 0),      // 南极
            SphereMath.LatLon(89.5, 100),   // 北极附近
            SphereMath.LatLon(-89.9, 270),  // 南极附近
            SphereMath.LatLon(0, 0),        // 赤道 0°
            SphereMath.LatLon(0, 90),       // 赤道 90°
            SphereMath.LatLon(0, 180),      // 赤道 180°
            SphereMath.LatLon(0, 270),      // 赤道 270°
            SphereMath.LatLon(0, 359.5),    // 经度边界
            SphereMath.LatLon(0, 359.99),   // 经度极近边界
            SphereMath.LatLon(-30, 270),    // 南半球
            SphereMath.LatLon(35.26438968, 45),
            SphereMath.LatLon(-58.9, 13.2),
            SphereMath.LatLon(20.9, 60.3),
            new SVec3(1f, 0f, 0f),
            new SVec3(-1f, 0f, 0f),
            new SVec3(0f, 1f, 0f),
            new SVec3(0f, -1f, 0f),
            new SVec3(0f, 0f, 1f),
            new SVec3(0f, 0f, -1f),
        };
        if (samples.Length > 0) list.Add(samples[0]);
        if (samples.Length > 10000) list.Add(samples[10000]);

        var rnd = new Random(20261213);
        for (int i = 0; i < 16; i++)
            list.Add(SphereMath.LatLon(rnd.NextDouble() * 180.0 - 90.0, rnd.NextDouble() * 360.0));
        return list.ToArray();
    }

    private static SVec3[] BuildSparseAndTiePoints()
    {
        var list = new List<SVec3>
        {
            // 对 (0, 0) 对称等距（验证 FindNearest 平局取最小原始下标）
            SphereMath.LatLon(10, 0),
            SphereMath.LatLon(-10, 0),
            SphereMath.LatLon(0, 10),
            SphereMath.LatLon(0, 350),
            // 完全重合的重复点
            SphereMath.LatLon(30, 60),
            SphereMath.LatLon(30, 60),
            // 极区对称点
            SphereMath.LatLon(85, 0),
            SphereMath.LatLon(85, 180),
        };
        var rnd = new Random(777);
        for (int i = 0; i < 24; i++)
            list.Add(SphereMath.LatLon(20.0 + rnd.NextDouble() * 50.0, 10.0 + rnd.NextDouble() * 80.0));
        return list.ToArray();
    }

    private static bool SameIndexSet(List<int> actual, List<int> expectedSorted)
    {
        if (actual.Count != expectedSorted.Count) return false;
        actual.Sort();
        for (int i = 0; i < actual.Count; i++)
            if (actual[i] != expectedSorted[i]) return false;
        return true;
    }

    private static string Fmt(SVec3 v)
    {
        var (lat, lon) = SphereMath.ToLatLon(v);
        return $"({lat:F2},{lon:F2})";
    }
}
