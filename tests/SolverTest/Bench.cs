using System;
using System.Collections.Generic;
using System.Diagnostics;

using DSP.ShieldPlanner.Solver;

/// <summary>
/// 求解器与 Shader 仿真器 优化 vs 暴力 对照基准（仅在 SOLVER_BENCH=1 时运行）。
/// 覆盖 0.5° 密网格场景 13（仅运行优化版 + Verify 对照，避免暴力法在 16w+ 候选上耗时过长）、
/// 1.0° 代表性求解场景、变半径禁区构建与 ATFieldSim 全套加速比。
/// </summary>
static class Bench
{
    public static void Run()
    {
        Console.WriteLine("================ DSP ShieldPlanner 优化 vs 暴力基准 ================");
        BenchScenario13();
        BenchBuildCandidatesZones();
        BenchSolveCases();
        BenchATFieldSim();
        Console.WriteLine("====================================================================");
    }

    static SVec3 SolverToGame(SVec3 s) => new(s.Y, s.Z, -s.X);

    static SVec3[] SolverToGameArray(SVec3[] arr)
    {
        var r = new SVec3[arr.Length];
        for (int i = 0; i < arr.Length; i++) r[i] = SolverToGame(arr[i]);
        return r;
    }

    static void BenchScenario13()
    {
        var rnd = new Random(20260816);
        var blocked = new SVec3[2742];
        for (int i = 0; i < blocked.Length; i++)
            blocked[i] = SphereMath.LatLon(rnd.NextDouble() * 180 - 90, rnd.NextDouble() * 360);
        var samples = SphereMath.FibSphere(20000);

        var sw = Stopwatch.StartNew();
        var cands = SphereCoverSolver.BuildCandidates(0.5, blocked, 0.1, Array.Empty<SVec3>(), 0.1);
        double buildMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var res = SphereCoverSolver.Solve(cands, samples, 52.0, "7", 8.0, null);
        double solveMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        double vOpt = SphereCoverSolver.Verify(res.ChosenDirs.ToArray(), 52.0, 41000);
        double vOptMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        double vBf = SphereCoverSolver.VerifyBruteForce(res.ChosenDirs.ToArray(), 52.0, 41000);
        double vBfMs = sw.Elapsed.TotalMilliseconds;

        Console.WriteLine($"[BENCH 场景13 0.5° α=52°] 候选={cands.Length} 建候选={buildMs:F1}ms 求解={solveMs:F1}ms " +
                          $"盾数={res.Chosen.Count} 复验={vOpt * 100:F4}% (Verify {vOptMs:F2}ms vs Brute {vBfMs:F2}ms, diff={Math.Abs(vOpt - vBf):E1})");
    }

    static void BenchBuildCandidatesZones()
    {
        var rnd = new Random(19);
        var zones = new List<BlockedZone>(5002);
        for (int i = 0; i < 5000; i++)
            zones.Add(new BlockedZone(
                SphereMath.LatLon(rnd.NextDouble() * 180.0 - 90.0, rnd.NextDouble() * 360.0),
                0.8 + rnd.NextDouble() * 2.7));
        zones.Add(new BlockedZone(SphereMath.LatLon(0, 90), 20.0));
        zones.Add(new BlockedZone(SphereMath.LatLon(-40, 250), 18.0));
        var arr = zones.ToArray();

        var sw = Stopwatch.StartNew();
        var opt = SphereCoverSolver.BuildCandidates(1.0, Array.Empty<SVec3>(), 1.5, Array.Empty<SVec3>(), 1.5, arr);
        double optMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var bf = SphereCoverSolver.BuildCandidatesBruteForce(1.0, Array.Empty<SVec3>(), 1.5, Array.Empty<SVec3>(), 1.5, arr);
        double bfMs = sw.Elapsed.TotalMilliseconds;

        Console.WriteLine($"[BENCH BuildCandidates 5002禁区] 候选={opt.Length}/{bf.Length} 优化={optMs:F1}ms 暴力={bfMs:F1}ms ({bfMs / Math.Max(0.1, optMs):F1}x)");
    }

    static void BenchSolveCases()
    {
        var samples = SphereMath.FibSphere(20000);
        var clean = SphereCoverSolver.BuildCandidates(1.0, Array.Empty<SVec3>(), 1.5, Array.Empty<SVec3>(), 1.5);
        var eqList = new List<SVec3>();
        for (double la = -20; la <= 20 + 1e-9; la += 1.0)
            for (double lo = 30; lo <= 150 + 1e-9; lo += 1.0)
                eqList.Add(SphereMath.LatLon(la, lo));
        var eqCands = SphereCoverSolver.BuildCandidates(1.0, eqList.ToArray(), 1.5, Array.Empty<SVec3>(), 1.5);
        var ex2 = new[] { SphereMath.LatLon(30.8, 213.5), SphereMath.LatLon(30.8, 262.1) };

        var cases = new (string name, SVec3[] cands, double alpha, string? seed, SVec3[]? init)[]
        {
            ("full 30° 纯贪心", clean, 30.0, null, null),
            ("full 38.05°", clean, 38.05, "20", null),
            ("full 38.05° + 赤道禁区", eqCands, 38.05, "20", null),
            ("full 38.05° + 已有2盾", clean, 38.05, "20", ex2),
        };

        foreach (var (name, cands, alpha, seed, init) in cases)
        {
            var sw = Stopwatch.StartNew();
            var rOpt = SphereCoverSolver.Solve(cands, samples, alpha, seed, 8.0, init);
            double optMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            var rBf = SphereCoverSolver.SolveBruteForce(cands, samples, alpha, seed, 8.0, init);
            double bfMs = sw.Elapsed.TotalMilliseconds;

            Console.WriteLine($"[BENCH Solve {name}] 盾数={rOpt.Chosen.Count}/{rBf.Chosen.Count} " +
                              $"优化={optMs:F1}ms 暴力={bfMs:F1}ms ({bfMs / Math.Max(0.1, optMs):F1}x)");
        }
    }

    static void BenchATFieldSim()
    {
        var meshGame = SphereMath.FibSphere(2617);
        var g20 = SolverToGameArray(Seeds.Twenty());

        var sw = Stopwatch.StartNew();
        var eOpt = ATFieldSim.Evaluate(g20, meshGame, 200f, 2.1f);
        double eOptMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var eBf = ATFieldSim.EvaluateBruteForce(g20, meshGame, 200f, 2.1f);
        double eBfMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var rOpt = ATFieldSim.FindRedundantTowers(g20, meshGame, 200f, 2.1f);
        double rOptMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var rBf = ATFieldSim.FindRedundantTowersBruteForce(g20, meshGame, 200f, 2.1f);
        double rBfMs = sw.Elapsed.TotalMilliseconds;

        Console.WriteLine($"[BENCH ATFieldSim.Evaluate 20盾] ΔFill={Math.Abs(eOpt.FillSum - eBf.FillSum)} 优化={eOptMs:F2}ms 暴力={eBfMs:F2}ms ({eBfMs / Math.Max(0.01, eOptMs):F1}x)");
        Console.WriteLine($"[BENCH ATFieldSim.FindRedundant 20盾] 冗余={rOpt.RedundantIndices.Count}/{rBf.RedundantIndices.Count} 优化={rOptMs:F2}ms 暴力={rBfMs:F2}ms ({rBfMs / Math.Max(0.01, rOptMs):F1}x)");

        var existingSolver = Seeds.Seven();
        var candidatesSolver = SphereCoverSolver.BuildCandidates(1.0, existingSolver, 1.5, Array.Empty<SVec3>(), 1.5);
        var samplesSolver = new SVec3[20000 + meshGame.Length];
        Array.Copy(SphereMath.FibSphere(20000), samplesSolver, 20000);
        for (int i = 0; i < meshGame.Length; i++)
            samplesSolver[20000 + i] = new SVec3(-meshGame[i].Z, meshGame[i].X, meshGame[i].Y);
        var baseRes = SphereCoverSolver.Solve(candidatesSolver, samplesSolver, 38.05, "20", 8.0, existingSolver);
        var chosenGame = new List<SVec3>(baseRes.ChosenDirs.Count);
        foreach (var d in baseRes.ChosenDirs) chosenGame.Add(SolverToGame(d));
        var initGame = SolverToGameArray(existingSolver);
        var candGame = SolverToGameArray(candidatesSolver);

        sw.Restart();
        var refOpt = ATFieldSim.RefineAndPrune(chosenGame, initGame, candGame, meshGame, true, 200f, 2.1f, 12);
        double refOptMs = sw.Elapsed.TotalMilliseconds;

        sw.Restart();
        var refBf = ATFieldSim.RefineAndPruneBruteForce(chosenGame, initGame, candGame, meshGame, true, 200f, 2.1f, 12);
        double refBfMs = sw.Elapsed.TotalMilliseconds;

        Console.WriteLine($"[BENCH ATFieldSim.RefineAndPrune 16c] 总盾={initGame.Length + refOpt.Dirs.Count}/{initGame.Length + refBf.Dirs.Count} " +
                          $"Fill={refOpt.FinalReport.FillRatio * 100:F4}% 优化={refOptMs:F1}ms 暴力={refBfMs:F1}ms ({refBfMs / Math.Max(0.1, refOptMs):F1}x)");
    }
}
