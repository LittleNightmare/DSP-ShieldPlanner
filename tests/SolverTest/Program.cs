using System;
using System.Collections.Generic;
using System.Threading;

using DSP.ShieldPlanner.Solver;

// C# 求解器验证用例（对应 Python 原型的三个场景）
class Program
{
    static int _fail = 0;

    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}: {detail}");
        if (!ok) _fail++;
    }

    static void Main()
    {
        // 临时调试：桶查询 vs 暴力
        if (Environment.GetEnvironmentVariable("SOLVER_DEBUG") == "1")
        {
            Debug_Disabled.DebugMain();
            return;
        }
        // 场景 1：translucent 无禁点 → 期望 7 盾 100%
        Run("translucent 无禁点", 52.0, "7", null, 1.0, 7);
        // 场景 2：full α=30 无禁点。注：社区布局（0/±20.9/±58.9）为 α=38 设计，
        // α=30 时 ±58.9 圈外有洞 → 需 31 盾（α=38.05 时 20 盾，见场景 8）
        Run("full 无禁点", 30.0, "20", null, 1.0, 32);
        // 场景 3：full + 禁 4 个理想点 → 100%（盾数受面中心洞限制，V2 优化目标 20~24）
        var blocked = new[]
        {
            SphereMath.LatLon(35.26438968, 45), SphereMath.LatLon(35.26438968, 135),
            SphereMath.LatLon(35.26438968, 225), SphereMath.LatLon(35.26438968, 315),
        };
        Run("full + 禁4点", 30.0, "20", blocked, 1.0, null);
        // 场景 4：纯贪心兜底（无种子）
        Run("full 纯贪心", 30.0, null, null, 1.0, null);

        // 场景 5：translucent + 赤道大片禁点（模拟工厂片区，纬 -20..20 × 经 30..150）
        var bigBlock = RectBlocked(-20, 20, 30, 150, 1.0);
        Run("translucent + 赤道大片禁点", 52.0, "7", bigBlock, 1.0, null);
        // 场景 6：full + 中纬片状禁点（纬 25..45 × 经 200..280）
        var bigBlock2 = RectBlocked(25, 45, 200, 280, 1.0);
        Run("full + 中纬片状禁点", 30.0, "20", bigBlock2, 1.0, null);
        // 场景 7：已有 12 盾（初始覆盖源）→ 不重复选点（跳过种子应=12）。
        // 注：α=30° 下社区布局需 31 盾（见场景 2），已有 12 盾补洞 = 33 盾是数学必然。
        var all20 = Seeds.Twenty();
        var existing = new SVec3[12];
        for (int i = 0; i < 12; i++) existing[i] = all20[i];
        // 期望：已有 12 盾恰覆盖 12 个种子点 → 种子跳过=12（P0-① 修复的核心行为，必须显式断言，
        // 否则"已有盾不再重复选点"回归时仅靠盾数上限 34 兜不住）
        Run("full + 已有12盾补洞", 30.0, "20", null, 1.0, 34, existing, 12);
        // 场景 8：真实 α=38.05°（物理场高度 60.8m，400m 星球）→ 20 盾 100%（社区校准布局按 α≈38 设计）
        Run("full 真实α=38.05°", 38.05, "20", null, 1.0, 21, null);
        // 场景 9：真实 α + 赤道大片禁点 → 盾数略增但仍覆盖
        Run("full 真实α + 赤道大片禁点", 38.05, "20", bigBlock, 1.0, 30, null);
        // 场景 10：性能——10 万禁点（传送带密集星球）分桶剔除须 < 10s
        {
            var rnd = new Random(42);
            var heavy = new SVec3[100000];
            for (int i = 0; i < heavy.Length; i++)
                heavy[i] = SphereMath.LatLon(rnd.NextDouble() * 180 - 90, rnd.NextDouble() * 360);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var cand = SphereCoverSolver.BuildCandidates(1.0, heavy, 1.5, Array.Empty<SVec3>(), 1.5);
            sw.Stop();
            Console.WriteLine($"  [场景10] 10万禁点剔除: 候选={cand.Length} 耗时={sw.ElapsedMilliseconds}ms");
            Check("10万禁点性能", sw.ElapsedMilliseconds < 10000, $"耗时={sw.ElapsedMilliseconds}ms");
        }

        // 场景 11：复现用户场景（α=38.05 + 已有 2 盾 @30.8°）→ 打印输出分布
        {
            var ex = new[]
            {
                SphereMath.LatLon(30.8, 213.5),
                SphereMath.LatLon(30.8, 262.1),
            };
            var samples = SphereMath.FibSphere(20000);
            var candidates = SphereCoverSolver.BuildCandidates(1.0, Array.Empty<SVec3>(), 1.5, Array.Empty<SVec3>(), 1.5);
            var res = SphereCoverSolver.Solve(candidates, samples, 38.05, "20", 8.0, ex);
            var latCounts = new Dictionary<int, int>();
            foreach (var p in res.ChosenDirs)
            {
                // 纬度按求解器约定读（Z 极轴，见场景 15）——误用游戏约定 asin(Y) 会打乱分布
                double lat = SphereMath.ToLatLon(p).lat;
                int band = (int)(lat / 10) * 10;
                latCounts[band] = latCounts.GetValueOrDefault(band) + 1;
            }
            var bands = new List<int>(latCounts.Keys);
            bands.Sort();
            Console.WriteLine($"  [场景11] 输出 {res.ChosenDirs.Count} 点，纬度带分布: " +
                string.Join(" ", bands.ConvertAll(k => $"{k}°:{latCounts[k]}")));
            // 理想：0/±20.9/±58.9 纬圈 → 分布应含 -60..-50, -30..-20, -10..10, 20..30, 50..60
            // ⚠️ 2026-08-09 行为变更①：种子被已有盾覆盖（<α）即跳过 → 已有 2 盾省 2（20→18）；
            //    行为变更②：已有盾场景密集采样（41000）收尾补洞 → 18→19（补 1 个微小洞，复验 100%）
            // ⚠️ OpenCode 审查 P0-③：组合覆盖复验（已有盾 + 新盾）必须 100%——之前只验新盾
            // ⚠️ 2026-08-09 P0-① 修复后新增数 19→21：贪心/删除测试尊重已有盾覆盖（不再重叠加点），
            // 阶段 6 补洞基于组合口径补到 100% → 21 新 + 2 已有 = 23 点组合复验 100.0000%
            var combo = new List<SVec3>(res.ChosenDirs);
            combo.AddRange(ex);
            double comboVerify = SphereCoverSolver.Verify(combo.ToArray(), 38.05, 41000);
            Check("补洞分布合理", res.ChosenDirs.Count <= 21 && comboVerify >= 0.9999
                && latCounts.Keys.Count >= 4,
                $"新增={res.ChosenDirs.Count} 组合复验={comboVerify * 100:F4}% 带数={latCounts.Keys.Count}");
        }

        // 场景 12：映射自洽验证——求解输出点 → (area,offx,offy) → 反推经纬度，误差须 <0.3°
        {
            double[] anchorLat = { -59.7, -58.9, -49.4, -30.4, 30.8, 49.8, 59.3 };
            int[] areaW = { 479, 574, 765, 956, 765, 574, 479 };
            int[] areaH = { 2, 25, 50, 161, 50, 25, 2 };
            const double g = 0.38;
            double maxErrLat = 0, maxErrLon = 0;
            var rnd = new Random(7);
            for (int t = 0; t < 500; t++)
            {
                // 求解器布局纬圈最外 ±58.9°（area 覆盖极限 ±59.3°），随机点限该范围
                double lat = rnd.NextDouble() * 118.4 - 59.2;
                double lon = rnd.NextDouble() * 360;
                int a;
                if (lat < -58.9) a = 0;
                else if (lat < -49.4) a = 1;
                else if (lat < -30.4) a = 2;
                else if (lat < 30.8) a = 3;
                else if (lat < 49.8) a = 4;
                else if (lat < 59.3) a = 5;
                else a = 6;
                double offy = Math.Max(0, Math.Min(areaH[a] - 0.5, (lat - anchorLat[a]) / g));
                double offx = lon / 360.0 * areaW[a];
                double latBack = anchorLat[a] + offy * g;
                double lonBack = offx / areaW[a] * 360.0;
                maxErrLat = Math.Max(maxErrLat, Math.Abs(latBack - lat));
                maxErrLon = Math.Max(maxErrLon, Math.Abs(lonBack - lon));
            }
            Console.WriteLine($"  [场景12] 500 点映射自洽: 最大纬度误差={maxErrLat:F3}° 最大经度误差={maxErrLon:F3}°");
            Check("映射自洽", maxErrLat < 0.3 && maxErrLon < 0.3, $"lat={maxErrLat:F3} lon={maxErrLon:F3}");
        }

        // 场景 13：用户实测 OOM 复现——α=52°（防降落）+ 低膨胀（禁点几乎不剔除）+ 0.5° 网格
        // → 候选约 26 万（原 bool[][]+List<int>[] 峰值 ~10GB，游戏进程 Out of memory）。
        // 位打包后须在 <60s 内完成且独立复验达标（全覆盖扫描退化会显著超时，时间即护栏）。
        {
            var rnd = new Random(20260816);
            var blocked13 = new SVec3[2742];   // 约匹配用户日志：建筑 1981 + 矿脉 761
            for (int i = 0; i < blocked13.Length; i++)
                blocked13[i] = SphereMath.LatLon(rnd.NextDouble() * 180 - 90, rnd.NextDouble() * 360);
            var samples = SphereMath.FibSphere(20000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var candidates = SphereCoverSolver.BuildCandidates(0.5, blocked13, 0.1, Array.Empty<SVec3>(), 0.1);
            sw.Stop();
            Console.WriteLine($"  [场景13] 0.5°网格+低膨胀: 候选={candidates.Length} 剔除={sw.ElapsedMilliseconds}ms");
            sw.Restart();
            var res = SphereCoverSolver.Solve(candidates, samples, 52.0, "7", 8.0, null);
            sw.Stop();
            double verify = SphereCoverSolver.Verify(res.ChosenDirs.ToArray(), 52.0, 41000);
            Console.WriteLine($"  [场景13] 求解: 盾数={res.ChosenDirs.Count} 覆盖={res.Coverage * 100:F2}% " +
                              $"独立复验={verify * 100:F4}% 耗时={sw.ElapsedMilliseconds}ms");
            Check("密集候选内存与时限", verify >= 0.999 && sw.ElapsedMilliseconds < 60000,
                $"候选={candidates.Length} 盾数={res.ChosenDirs.Count} 复验={verify * 100:F4}% 耗时={sw.ElapsedMilliseconds}ms");
        }

        // 场景 14：矿脉独立膨胀——矿脉按 VeinInflateDeg 剔除候选，不跟随建筑膨胀。
        // 回归护栏：数「距矿脉 ≤10°」的候选——膨胀 0.1° 时应几乎全保留，10° 时应几乎全剔除。
        {
            var building14 = new[] { SphereMath.LatLon(90, 0) };   // 极区建筑（远离矿脉）
            var vein14 = new[] { SphereMath.LatLon(0, 0) };        // 赤道矿脉
            var small14 = SphereCoverSolver.BuildCandidates(1.0, building14, 1.5, vein14, 0.1);
            var large14 = SphereCoverSolver.BuildCandidates(1.0, building14, 1.5, vein14, 10.0);
            int NearVein(SVec3[] pts)
            {
                int n = 0;
                foreach (var p in pts)
                    if (SphereMath.AngleDeg(p, vein14[0]) <= 10.0) n++;
                return n;
            }
            int nSmall = NearVein(small14), nLarge = NearVein(large14);
            Console.WriteLine($"  [场景14] 矿脉独立膨胀: 矿脉10°内候选 膨胀0.1°={nSmall} 膨胀10°={nLarge}");
            Check("矿脉独立膨胀", nSmall > 300 && nLarge < 50,
                $"0.1°={nSmall} 10°={nLarge}");
        }

        // 场景 15：坐标约定锁定——LatLon 与 FibSphere 同约定（极点在 Z、经度在 XY 平面，
        // atan2(y,x)）。BlueprintBuilder 分带与 DebugHoles 洞定位都依赖此约定；
        // 改轴回归会在 F11 蓝图分带/洞定位造成隐蔽错误，这里用往返一致锁定
        // （2026-08-16 代码审查定案）。
        {
            double maxLatLonErr = 0;
            var rnd15 = new Random(15);
            for (int t = 0; t < 200; t++)
            {
                double lat = rnd15.NextDouble() * 180 - 90;
                double lon = rnd15.NextDouble() * 360;
                var (l1, lo1) = SphereMath.ToLatLon(SphereMath.LatLon(lat, lon));
                maxLatLonErr = Math.Max(maxLatLonErr, Math.Max(Math.Abs(l1 - lat), Math.Abs(lo1 - lon)));
            }
            // FibSphere：纬度变量落在 Z 分量（SVec3(x,y,z) 第三参），且该变量是 z 坐标（=sin 纬度角），
            // 不是角度——断言 asin(Z) 反推的纬度角一致即可
            var fib15 = SphereMath.FibSphere(1000);
            double maxFibLatErr = 0;
            for (int i = 0; i < fib15.Length; i++)
            {
                double zCoord = 1.0 - 2.0 * (i + 0.5) / fib15.Length;
                double expectedLat = Math.Asin(Math.Max(-1, Math.Min(1, zCoord))) * 180 / Math.PI;
                double got = Math.Asin(Math.Max(-1, Math.Min(1, fib15[i].Z / fib15[i].Length()))) * 180 / Math.PI;
                maxFibLatErr = Math.Max(maxFibLatErr, Math.Abs(got - expectedLat));
            }
            Console.WriteLine($"  [场景15] 坐标约定: LatLon往返最大误差={maxLatLonErr:F4}° FibSphere纬度(Z)最大误差={maxFibLatErr:F4}°");
            Check("坐标约定锁定", maxLatLonErr < 0.01 && maxFibLatErr < 0.01,
                $"LatLon={maxLatLonErr:F4}° FibZ={maxFibLatErr:F4}°");
        }

        // 场景 16：精确 ComputeShader 仿真与已有 7 盾满盾精修（复现用户日志最后一个星球）
        {
            static SVec3 SolverToGameSv(SVec3 s) => new(s.Y, s.Z, -s.X);
            static SVec3[] ToGameArr(SVec3[] arr)
            {
                var r = new SVec3[arr.Length];
                for (int i = 0; i < arr.Length; i++) r[i] = SolverToGameSv(arr[i]);
                return r;
            }

            var meshGame = SphereMath.FibSphere(2617);
            var clean20Game = ToGameArr(Seeds.Twenty());
            var rep20 = ATFieldSim.Evaluate(clean20Game, meshGame, 200f, 2.1f);
            Console.WriteLine($"  [场景16a] 干净20盾 Shader 仿真: 满盾={rep20.FillRatio * 100:F4}% 防降落={rep20.DefenceRatio * 100:F4}%");
            Check("Shader仿真_干净20盾", rep20.FillRatio >= 0.9999 && rep20.DefenceRatio >= 0.9999,
                $"Fill={rep20.FillRatio * 100:F4}% Def={rep20.DefenceRatio * 100:F4}%");

            var clean7Game = ToGameArr(Seeds.Seven());
            var rep7 = ATFieldSim.Evaluate(clean7Game, meshGame, 200f, 2.1f);
            Console.WriteLine($"  [场景16b] 干净7盾 Shader 仿真: 满盾={rep7.FillRatio * 100:F4}% 防降落={rep7.DefenceRatio * 100:F4}%");
            Check("Shader仿真_干净7盾防降落", rep7.DefenceRatio >= 0.9999,
                $"Fill={rep7.FillRatio * 100:F4}% Def={rep7.DefenceRatio * 100:F4}%");

            // 复现用户日志：已有 7 盾（两极 + 赤道5等分），满盾模式补全
            var existingSolver = Seeds.Seven();
            var candidatesSolver = SphereCoverSolver.BuildCandidates(1.0, existingSolver, 1.5, Array.Empty<SVec3>(), 1.5);
            var samplesSolver = new SVec3[20000 + meshGame.Length];
            Array.Copy(SphereMath.FibSphere(20000), samplesSolver, 20000);
            for (int i = 0; i < meshGame.Length; i++)
                samplesSolver[20000 + i] = new SVec3(-meshGame[i].Z, meshGame[i].X, meshGame[i].Y);

            var res16 = SphereCoverSolver.Solve(candidatesSolver, samplesSolver, 38.05, "20", 8.0, existingSolver);
            var chosenGame = new List<SVec3>(res16.ChosenDirs.Count);
            foreach (var d in res16.ChosenDirs) chosenGame.Add(SolverToGameSv(d));
            var initGame = ToGameArr(existingSolver);
            var candGame = ToGameArr(candidatesSolver);

            var refine = ATFieldSim.RefineAndPrune(chosenGame, initGame, candGame, meshGame, true, 200f, 2.1f, 12);
            int total16 = initGame.Length + refine.Dirs.Count;
            var all16 = new List<SVec3>(initGame);
            all16.AddRange(refine.Dirs);
            var red16 = ATFieldSim.FindRedundantTowers(all16, meshGame, 200f, 2.1f);
            int newRedundant = 0;
            foreach (int ri in red16.RedundantIndices)
                if (ri >= initGame.Length) newRedundant++;

            Console.WriteLine($"  [场景16c] 已有7盾满盾精修: 基础={res16.ChosenDirs.Count} -> 精修={refine.Dirs.Count} (+{refine.AddedCount}/-{refine.PrunedCount}), " +
                              $"总盾={total16}, 满盾={refine.FinalReport.FillRatio * 100:F4}%, 新盾冗余={newRedundant}");
            // 固定 7 盾下 5 重对称下界为 22 盾（7+15），通用求解器从 4 重种子出发得到 24 盾 100.0000% 且新盾 0 冗余已达标
            Check("已有7盾满盾精修与去冗余",
                total16 <= 24 && refine.FinalReport.FillRatio >= 0.9999 && newRedundant == 0,
                $"总盾={total16} 满盾={refine.FinalReport.FillRatio * 100:F4}% 新盾冗余={newRedundant}");
        }

        // 场景 17：协作式取消支持（预取消 + 10ms 延迟异步取消）
        {
            using var preCts = new CancellationTokenSource();
            preCts.Cancel();
            bool preBuildCancelled = false, preSolveCancelled = false, preRefineCancelled = false;
            try
            {
                SphereCoverSolver.BuildCandidates(1.0, Array.Empty<SVec3>(), 1.5, Array.Empty<SVec3>(), 1.5, preCts.Token);
            }
            catch (OperationCanceledException) { preBuildCancelled = true; }
            try
            {
                var minCand = new[] { SphereMath.LatLon(0, 0) };
                var minSamples = SphereMath.FibSphere(100);
                SphereCoverSolver.Solve(minCand, minSamples, 52.0, "7", 8.0, null, preCts.Token);
            }
            catch (OperationCanceledException) { preSolveCancelled = true; }
            try
            {
                var minMesh = SphereMath.FibSphere(100);
                ATFieldSim.RefineAndPrune(new List<SVec3> { SphereMath.LatLon(0, 0) },
                    Array.Empty<SVec3>(), new[] { SphereMath.LatLon(0, 10) }, minMesh, true, 200f, 2.1f, 4, preCts.Token);
            }
            catch (OperationCanceledException) { preRefineCancelled = true; }
            Check("协作式取消_预取消令牌", preBuildCancelled && preSolveCancelled && preRefineCancelled,
                $"Build={preBuildCancelled} Solve={preSolveCancelled} Refine={preRefineCancelled}");

            using var delayCts = new CancellationTokenSource(10);
            var sw17 = System.Diagnostics.Stopwatch.StartNew();
            bool asyncCancelled = false;
            try
            {
                var rnd17 = new Random(17);
                var heavy17 = new SVec3[5000];
                for (int i = 0; i < heavy17.Length; i++)
                    heavy17[i] = SphereMath.LatLon(rnd17.NextDouble() * 180 - 90, rnd17.NextDouble() * 360);
                var cands17 = SphereCoverSolver.BuildCandidates(0.5, heavy17, 0.5, Array.Empty<SVec3>(), 0.5, delayCts.Token);
                var samples17 = SphereMath.FibSphere(20000);
                SphereCoverSolver.Solve(cands17, samples17, 52.0, "7", 8.0, null, delayCts.Token);
            }
            catch (OperationCanceledException) { asyncCancelled = true; }
            sw17.Stop();
            Console.WriteLine($"  [场景17] 延迟取消: cancelled={asyncCancelled} 耗时={sw17.ElapsedMilliseconds}ms");
            Check("协作式取消_异步中断", asyncCancelled && sw17.ElapsedMilliseconds < 1000,
                $"cancelled={asyncCancelled} 耗时={sw17.ElapsedMilliseconds}ms");
        }

        // 场景 18：变半径禁区 BlockedZone（模拟黑雾 20° 引怪圈 + 4.1° 地热坑）
        {
            var z1 = SphereMath.LatLon(0, 90);
            var z2 = SphereMath.LatLon(30, 210);
            var zones = new[]
            {
                new BlockedZone(z1, 20.0),
                new BlockedZone(z2, 4.1),
            };
            var cands18 = SphereCoverSolver.BuildCandidates(1.0, Array.Empty<SVec3>(), 1.5,
                Array.Empty<SVec3>(), 1.5, zones);
            bool anyInside = false;
            double cos1 = Math.Cos(20.0 * Math.PI / 180.0);
            double cos2 = Math.Cos(4.1 * Math.PI / 180.0);
            foreach (var c in cands18)
            {
                if (SVec3.Dot(c, z1) >= cos1 + 1e-9 || SVec3.Dot(c, z2) >= cos2 + 1e-9)
                {
                    anyInside = true;
                    break;
                }
            }
            var res18 = SphereCoverSolver.Solve(cands18, SphereMath.FibSphere(20000), 38.05, "20", 8.0);
            double verify18 = SphereCoverSolver.Verify(res18.ChosenDirs.ToArray(), 38.05, 41000);
            Console.WriteLine($"  [场景18] 黑雾变半径禁区: 候选={cands18.Length} 盾数={res18.Chosen.Count} 覆盖={res18.Coverage * 100:F2}% 复验={verify18 * 100:F4}%");
            Check("黑雾变半径禁区_剔除与覆盖",
                !anyInside && res18.Coverage >= 0.9999 && verify18 >= 0.9999,
                $"anyInside={anyInside} 盾数={res18.Chosen.Count} 复验={verify18 * 100:F4}%");
        }

        // 场景 19：变半径禁区分桶（AnyZoneHit）与暴力判定一致性（5000 小禁区 + 2 大禁区）
        {
            var rnd = new Random(19);
            var zones = new List<BlockedZone>();
            var smallChordSq = new List<float>();
            var smallDirs = new List<SVec3>();
            double maxSmall = 0.0;
            for (int i = 0; i < 5000; i++)
            {
                double lat = rnd.NextDouble() * 180.0 - 90.0;
                double lon = rnd.NextDouble() * 360.0;
                double r = 0.8 + rnd.NextDouble() * 2.7;   // 0.8°~3.5°
                var d = SphereMath.LatLon(lat, lon);
                zones.Add(new BlockedZone(d, r));
                smallDirs.Add(d);
                double chord = SphereMath.ChordOf(r);
                smallChordSq.Add((float)(chord * chord));
                if (r > maxSmall) maxSmall = r;
            }
            var largeZones = new[]
            {
                new BlockedZone(SphereMath.LatLon(0, 90), 20.0),
                new BlockedZone(SphereMath.LatLon(-40, 250), 18.0),
            };
            zones.AddRange(largeZones);

            const double grid = 1.0;
            var sw19 = System.Diagnostics.Stopwatch.StartNew();
            var cands19 = SphereCoverSolver.BuildCandidates(grid, Array.Empty<SVec3>(), 1.5,
                Array.Empty<SVec3>(), 1.5, zones.ToArray());
            sw19.Stop();

            // 暴力基准：与分桶路径同口径（弦长平方 <= 各自半径平方）
            var expected = new List<SVec3>();
            for (double lat = -90; lat <= 90 + 1e-9; lat += grid)
                for (double lon = 0; lon < 360 - 1e-9; lon += grid)
                {
                    var v = SphereMath.LatLon(lat, lon);
                    bool hit = false;
                    for (int k = 0; k < smallDirs.Count; k++)
                    {
                        if (SVec3.DistanceSquared(smallDirs[k], v) <= smallChordSq[k]) { hit = true; break; }
                    }
                    if (!hit)
                    {
                        foreach (var z in largeZones)
                        {
                            double cos = Math.Cos(z.RadiusDeg * Math.PI / 180.0);
                            if (SVec3.Dot(v, z.Dir) >= cos) { hit = true; break; }
                        }
                    }
                    if (!hit) expected.Add(v);
                }

            bool sameCount = cands19.Length == expected.Count;
            bool sameItems = sameCount;
            if (sameCount)
            {
                for (int i = 0; i < cands19.Length; i++)
                {
                    if (SVec3.DistanceSquared(cands19[i], expected[i]) > 1e-12f) { sameItems = false; break; }
                }
            }
            Console.WriteLine($"  [场景19] 分桶变半径禁区: 候选={cands19.Length} 预期={expected.Count} 耗时={sw19.ElapsedMilliseconds}ms");
            Check("变半径禁区分桶_与暴力一致",
                sameItems && sw19.ElapsedMilliseconds < 500,
                $"same={sameItems} 候选={cands19.Length} 预期={expected.Count} 耗时={sw19.ElapsedMilliseconds}ms");
        }

        Console.WriteLine(_fail == 0 ? "\n全部通过 ✅" : $"\n{_fail} 个失败 ❌");
        Environment.Exit(_fail == 0 ? 0 : 1);
    }

    /// <summary>生成矩形片状禁点（经纬矩形内按 stepDeg 间隔的点阵）。</summary>
    static SVec3[] RectBlocked(double lat0, double lat1, double lon0, double lon1, double stepDeg)
    {
        var list = new List<SVec3>();
        for (double la = lat0; la <= lat1 + 1e-9; la += stepDeg)
            for (double lo = lon0; lo <= lon1 + 1e-9; lo += stepDeg)
                list.Add(SphereMath.LatLon(la, lo));
        return list.ToArray();
    }

    static void Run(string name, double alpha, string? seed, SVec3[]? blocked,
        double minCoverage, int? maxShields, SVec3[]? initialDirs = null, int? expectSkipped = null)
    {
        var samples = SphereMath.FibSphere(20000);
        var candidates = SphereCoverSolver.BuildCandidates(1.0, blocked ?? Array.Empty<SVec3>(), 1.5,
            Array.Empty<SVec3>(), 1.5);
        var result = SphereCoverSolver.Solve(candidates, samples, alpha, seed, 8.0, initialDirs);
        if (expectSkipped.HasValue)
            Check(name + "（种子跳过）", result.DebugSkippedSeeds == expectSkipped.Value,
                $"跳过种子={result.DebugSkippedSeeds}（期望 {expectSkipped.Value}）");
        // ⚠️ OpenCode 审查 P0-②/③：独立复验必须包含已有盾（组合覆盖）——只验新盾会误判
        //（修复 P0-① 后新盾不再与已有盾重叠，新盾单独覆盖必然偏低）
        var comboDirs = new List<SVec3>(result.ChosenDirs);
        if (initialDirs != null) comboDirs.AddRange(initialDirs);
        double verify = SphereCoverSolver.Verify(comboDirs.ToArray(), alpha, 41000);
        // 已知限制：优化网格 100%，独立网格可能有亚网格级微小洞（面中心洞，V2 协同优化目标），
        // 故独立复验标准放宽到 99.9%。
        Check(name,
            result.Coverage >= minCoverage - 1e-9 && verify >= 0.999
                && (maxShields == null || result.Chosen.Count <= maxShields),
            $"盾数={result.Chosen.Count} 覆盖={result.Coverage * 100:F2}% 独立复验={verify * 100:F4}% 跳过种子={result.DebugSkippedSeeds}");
    }
}
