using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Placement;
using DSP.ShieldPlanner.Solver;
using DSP.ShieldPlanner.UI;
using UnityEngine;

namespace DSP.ShieldPlanner;

[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log = null!;

    /// <summary>插件单例（面板按钮/内部方法取实例用）。</summary>
    public static Plugin Instance = null!;

    // —— 求解任务状态（UI 阶段状态机：Idle ↔ Computing，见 docs/TODO.md 边界安全定案）——
    private Task<PlanOutcome>? _task;
    private PlanetData? _taskPlanet;
    private bool _taskPlace;
    private bool _taskAsBlueprint;
    private List<SVec3>? _taskExisting;   // 已有护盾（对齐参考，蓝图模式用）
    private PlanSnapshot? _taskSnap;      // 快照副本（落地前对比建造变化用）
    private bool _pausedLogged;           // 暂停延迟落地只提示一次

    // 蓝图结果缓存：求解完成时玩家正处建造/粘贴模式 → 退出后自动打开粘贴
    private List<SVec3>? _pendingBlueprint;
    private PlanetData? _pendingPlanet;
    private List<SVec3>? _pendingExisting;

    private float _configSaveAt;          // 配置定时落盘（面板拖动时不高频写盘）

    private double _lastFill = -1.0;   // 上次诊断的全球填充度（差值反推用）
    private int _lastCount = -1;       // 上次诊断的护盾数

    /// <summary>最近一次求解实际使用的 α（诊断冗余判定用"真实罩子口径"，勿用反推值——反推在塔多时严重低估）。</summary>
    public static double LastSolveAlpha = -1.0;

    private void Awake()
    {
        Log = Logger;
        Instance = this;
        PluginConfig.Init(Config);
        Config.SaveOnConfigSet = false;   // 面板滑块拖动不逐帧写盘，改为定时 Save
        Log.LogInfo($"[{PluginInfo.PLUGIN_NAME}] 加载成功 v{PluginInfo.PLUGIN_VERSION}（Ctrl+Shift+F8 打开设置面板）");
    }

    private void OnDestroy()
    {
        _task = null;              // 后台任务结果直接丢弃，不落地（防关游戏残留 NRE）
        _pendingBlueprint = null;
        ShieldPlannerUI.OnModDestroy();
        Log.LogInfo("[ShieldPlanner] mod 卸载：未完成的结果已丢弃");
    }

    private void Update()
    {
        // 配置定时落盘（SaveOnConfigSet=false 时手动保存）
        if (Time.time >= _configSaveAt)
        {
            _configSaveAt = Time.time + 2f;
            Config.Save();
        }

        // 每帧驱动已打开的设置面板（Esc 关闭、状态计时、尺寸锁死）
        ShieldPlannerUI.Tick();

        // —— 后台任务分支（求解中：全部触发键禁用）——
        if (_task != null)
        {
            if (_task.IsCompleted)
            {
                // 暂停（Esc）时延迟落地，恢复后再执行
                if (GameMain.isPaused)
                {
                    if (!_pausedLogged)
                    {
                        _pausedLogged = true;
                        Log.LogInfo("[ShieldPlanner] 游戏暂停中，求解结果等待恢复后落地");
                    }
                    return;
                }
                _pausedLogged = false;
                LandResult();
            }
            else
            {
                // 求解中：诊断等触发键被禁用（本分支拦截），提示一声
                if (PluginConfig.HotkeyDiagnostic.Value.IsDown())
                    Log.LogInfo("[ShieldPlanner] 求解中，诊断热键暂不可用（完成后即可）");
                ShieldPlannerUI.SetBusy(true);
            }
            return;
        }

        // Idle：蓝图结果缓存 → 玩家退出建造/粘贴模式后自动打开粘贴
        if (_pendingBlueprint != null)
        {
            if (!PlayerInBuildMode())
            {
                var dirs = _pendingBlueprint;
                var planet = _pendingPlanet;
                if (planet == null)
                {
                    _pendingBlueprint = null;   // 目标星球已失效（切存档等），丢弃
                    return;
                }
                var existing = _pendingExisting;
                _pendingBlueprint = null;
                OpenPasteBlueprint(planet, dirs, existing);
            }
            else
            {
                ShieldPlannerUI.SetBusy(true);   // 等待期间保持按钮禁用（避免重复触发）
                return;
            }
        }
        ShieldPlannerUI.SetBusy(false);

        if (GameMain.localPlanet == null)
        {
            // 离开星球后若面板仍开着，允许按开关热键关闭（但不允许在太空新开面板）
            if (ShieldPlannerUI.IsOpen && PluginConfig.HotkeyTogglePanel.Value.IsDown())
                ShieldPlannerUI.Toggle();
            return;
        }

        // 面板开关（默认绑定）
        if (PluginConfig.HotkeyTogglePanel.Value.IsDown())
        {
            ShieldPlannerUI.Toggle();
            return;
        }

        // 动作热键（计划/代拍/蓝图）：默认不绑定，按需在 cfg [Hotkeys] 绑定；面板按钮是主入口
        bool plan = PluginConfig.HotkeyPlan.Value.IsDown();
        bool place = PluginConfig.HotkeyPlace.Value.IsDown();
        bool asBlueprint = PluginConfig.HotkeyBlueprint.Value.IsDown();
        if (plan || place || asBlueprint)
        {
            TryTrigger(place, asBlueprint);
            return;
        }

        // 诊断热键：读取官方覆盖% + 反推 α（真实数据，非猜测）。默认不绑定。
        if (PluginConfig.HotkeyDiagnostic.Value.IsDown())
            RunDiagnostic();
    }

    /// <summary>实测诊断（面板「诊断」按钮或诊断热键共用）：读官方填充度/防御覆盖度 + 反推 α。
    /// 注意：护盾充能分阶段（1.44GJ 启动低空/半透明，2.88GJ 支撑力100%），必须等充满（>2.88GJ）后测。</summary>
    internal static void RunDiagnostic()
    {
        if (Instance._task != null)
        {
            Log.LogInfo("[ShieldPlanner] 求解中，暂不可诊断（完成后即可）");
            ShieldPlannerUI.ShowBanner("求解中，请等待完成后再诊断", 5f);
            return;
        }
        var curPlanet = GameMain.localPlanet;
        if (curPlanet == null || curPlanet.type == EPlanetType.Gas)
        {
            string msg = curPlanet == null ? "需在星球上执行诊断" : "气态行星无护盾系统";
            Log.LogWarning($"[ShieldPlanner] 诊断：{msg}");
            ShieldPlannerUI.ShowBanner($"ShieldPlanner：{msg}", 5f);
            ShieldPlannerUI.SetStatus($"状态：{msg}");
            return;
        }
        var atf = ShieldInfo.GetATField();
        if (atf == null)
        {
            Log.LogWarning("[ShieldPlanner] 诊断：无护盾系统数据");
            ShieldPlannerUI.ShowBanner("当前星球暂无护盾系统数据（请先建造至少 1 座护盾）", 6f);
            ShieldPlannerUI.SetStatus("诊断：当前星球暂无护盾系统数据");
            return;
        }
        var inst = Instance;
        int n = atf.generatorCount;
        double fill = ShieldInfo.GetGlobeFillRatio(atf);
        double defCov = ShieldInfo.GetGlobeDefenceCoverageRatio(atf);
        double? alpha = ShieldInfo.EstimateAlpha(atf);
        float k = ShieldInfo.GetK(atf);   // 游戏数据：护盾场衰减参数（默认材质也读得到）
        // 几何实测诊断：塔坐标模长 + 物理网格顶点模长（定案 α 公式用）
        var gens = ShieldInfo.GetGenerators(atf);
        if (gens.Count > 0)
        {
            var h = gens[0];
            float hm = Mathf.Sqrt(h.x * h.x + h.y * h.y + h.z * h.z);
            Log.LogInfo($"[ShieldPlanner] 塔1坐标=({h.x:F1},{h.y:F1},{h.z:F1}) 模长={hm:F1}, 场强w={h.w:F4} | " +
                        $"星球半径={curPlanet.realRadius:F1}");
        }
        if (atf.physicsMeshVertsOriginal != null && atf.physicsMeshVertsOriginal.Length > 0)
            Log.LogInfo($"[ShieldPlanner] 物理网格顶点[0]模长={atf.physicsMeshVertsOriginal[0].magnitude:F2}, 顶点数={atf.physicsMeshVertsOriginal.Length}");
        // 充能阶段判断（总能量池；bwiki：1.44GJ 启动低空，2.88GJ 支撑力100%）
        long e = atf.energy;
        string stage = e < 1_440_000_000L ? "未启动(<1.44GJ) ⚠️不可测"
            : e < 2_880_000_000L ? "低空护盾(1.44~2.88GJ) ⚠️α偏小"
            : e >= atf.energyMax - 1 ? "已充满 ✅可测"
            : "满支撑(≥2.88GJ) ✅可测";
        string stageShort = e < 1_440_000_000L ? "未启动"
            : e < 2_880_000_000L ? "低空"
            : e >= atf.energyMax - 1 ? "已充满"
            : "满支撑";
        Log.LogInfo($"[ShieldPlanner] 诊断实测：护盾塔 {n} 个 | 能量 {e / 1e9:F2}GJ/{atf.energyMax / 1e9:F2}GJ [{stage}] | " +
                    $"_K={k:F4}（游戏材质参数）| 球壳完整度(满盾) {fill * 100:F4}% | 防降落覆盖 {defCov * 100:F4}%");
        // 差值反推：与上次诊断相比，fillRatio 增量 = 单塔净新增（更准，不受重叠低估）
        if (inst._lastFill >= 0 && fill > inst._lastFill && n > inst._lastCount)
        {
            double delta = fill - inst._lastFill;
            int added = n - inst._lastCount;
            double perTower = delta / added;
            if (perTower > 0.0 && perTower < 0.5)
            {
                double cosA = 1.0 - 2.0 * perTower;
                double alphaSingle = System.Math.Acos(cosA) * 180.0 / System.Math.PI;
                Log.LogInfo($"[ShieldPlanner] 差值反推（新增 {added} 塔，单塔净完整度 {perTower * 100:F3}%）→ 等效单塔 α ≈ {alphaSingle:F2}°");
            }
        }
        inst._lastFill = fill;
        inst._lastCount = n;
        if (alpha.HasValue && n <= 2 && defCov < 0.9)
            Log.LogInfo($"[ShieldPlanner] 单塔参考（少数塔防降落口径）：反推 α ≈ {alpha.Value:F1}°（满盾建议按星球半径自动计算）");

        int redundantCount = 0;
        {
            var planet = curPlanet;
            float simK = k > 0.01f ? k : 2.1f;
            float simR = planet.realRadius > 1f ? planet.realRadius : 200f;
            var vt = atf.physicsMeshVertsOriginal;
            if (vt != null && vt.Length > 0 && gens.Count > 0)
            {
                var dirs = new List<SVec3>(gens.Count);
                foreach (var g in gens)
                {
                    var sv = new SVec3(g.x, g.y, g.z);
                    float l = sv.Length();
                    if (l > 1e-4f) dirs.Add(new SVec3(sv.X / l, sv.Y / l, sv.Z / l));
                }
                var mv = new SVec3[vt.Length];
                for (int i = 0; i < vt.Length; i++)
                {
                    var w = vt[i].normalized;
                    mv[i] = new SVec3(w.x, w.y, w.z);
                }

                var simReport = ATFieldSim.Evaluate(dirs, mv, simR, simK);
                var redReport = ATFieldSim.FindRedundantTowers(dirs, mv, simR, simK);

                var blockedDiag = new List<SVec3>();
                var factory = planet.factory;
                if (factory != null)
                {
                    var excl = new HashSet<int> { ShieldPlannerRunner.ShieldProtoId };
                    foreach (var b in FactoryScanner.ScanBuildings(factory, 1, excl))
                    {
                        var s = new SVec3(b.x, b.y, b.z);
                        float l = s.Length();
                        if (l > 1e-4f) blockedDiag.Add(new SVec3(s.X / l, s.Y / l, s.Z / l));
                    }
                    if (PluginConfig.BlockVeins.Value)
                        foreach (var v in FactoryScanner.ScanVeins(factory))
                        {
                            var s = new SVec3(v.x, v.y, v.z);
                            float l = s.Length();
                            if (l > 1e-4f) blockedDiag.Add(new SVec3(s.X / l, s.Y / l, s.Z / l));
                        }
                }

                Log.LogInfo($"[ShieldPlanner] —— 精确 Shader 逐塔分析（顶点 {mv.Length}，R={simR:F1}m，_K={simK:F2}）——");
                var nearBlocks = new List<double>();
                for (int i = 0; i < dirs.Count; i++)
                {
                    double nearTower = 360.0, nearBlock = 360.0;
                    for (int kk = 0; kk < dirs.Count; kk++)
                        if (kk != i)
                        {
                            double a = SphereMath.AngleDeg(dirs[i], dirs[kk]);
                            if (a < nearTower) nearTower = a;
                        }
                    foreach (var b in blockedDiag)
                    {
                        double a = SphereMath.AngleDeg(dirs[i], b);
                        if (a < nearBlock) nearBlock = a;
                    }
                    double lat = System.Math.Asin(System.Math.Max(-1, System.Math.Min(1, dirs[i].Y / dirs[i].Length()))) * 180 / System.Math.PI;
                    double lon = System.Math.Atan2(dirs[i].X, -dirs[i].Z) * 180 / System.Math.PI;
                    nearBlocks.Add(nearBlock);
                    double fDrop = redReport.FillDrops[i] * 100.0;
                    double dDrop = redReport.DefDrops[i] * 100.0;
                    Log.LogInfo($"[ShieldPlanner] 塔 {i + 1} ({lat:F1}°,{lon:F1}°): 距塔 {(nearTower > 300 ? "∞" : nearTower.ToString("F1") + "°")} " +
                                $"距禁点 {(nearBlock > 300 ? "∞" : nearBlock.ToString("F1") + "°")} | 移除跌落: 满盾 -{fDrop:F3}% / 防降落 -{dDrop:F3}%");
                }
                Log.LogInfo($"[ShieldPlanner] 精确 Shader 仿真校核：满盾完整度 {simReport.FillRatio * 100:F4}% | 防降落覆盖 {simReport.DefenceRatio * 100:F4}%");

                if (fill < 0.9999 && simReport.WorstFillIdx >= 0)
                {
                    var w = mv[simReport.WorstFillIdx];
                    double wLat = System.Math.Asin(System.Math.Max(-1, System.Math.Min(1, w.Y))) * 180 / System.Math.PI;
                    double wLon = System.Math.Atan2(w.X, -w.Z) * 180 / System.Math.PI;
                    if (wLon < 0) wLon += 360.0;
                    Log.LogInfo($"[ShieldPlanner] 当前最大缺口（满盾口径）：({wLat:F1}°, {wLon:F1}°) 处填充 {simReport.WorstFillVal * 100:F1}%");
                }

                var redundant = new List<int>();
                foreach (int idx in redReport.RedundantIndices) redundant.Add(idx + 1);
                redundantCount = redundant.Count;
                double minBlock = 360.0, medBlock = 360.0;
                if (nearBlocks.Count > 0)
                {
                    nearBlocks.Sort();
                    minBlock = nearBlocks[0];
                    medBlock = nearBlocks[nearBlocks.Count / 2];
                }
                double curInflate = PluginConfig.BlockInflateDeg.Value;
                Log.LogInfo($"[ShieldPlanner] 真实冗余塔（移除后满盾与防降落均无跌落）：" +
                            (redundant.Count > 0
                                ? $"塔 {string.Join("、", redundant)}（共 {redundant.Count} 座可安全拆除）"
                                : "无（每座塔均对完整度或防降落有实际贡献）"));
                Log.LogInfo($"[ShieldPlanner] 避让余量统计：距禁点最近 {(minBlock > 300 ? "∞" : minBlock.ToString("F1") + "°")}，" +
                            $"中位 {(medBlock > 300 ? "∞" : medBlock.ToString("F1") + "°")}（当前建筑避让缓冲={curInflate:F1}°）");
            }
        }

        if (n <= 0)
        {
            ShieldPlannerUI.SetStatus("诊断：当前星球暂无护盾塔（防降落 0.00%）");
            ShieldPlannerUI.ShowBanner("诊断：当前星球暂无护盾塔（防降落 0.00%）", 6f);
        }
        else
        {
            string redundantTip = redundantCount > 0 ? $" | 可拆冗余 {redundantCount} 塔(详见日志)" : "";
            string summary = $"诊断：{n} 塔 | 满盾 {fill * 100:F2}% | 防降落 {defCov * 100:F2}% [{stageShort}]{redundantTip}";
            ShieldPlannerUI.SetStatus(summary);
            ShieldPlannerUI.ShowBanner(summary, 7f);
        }
    }

    /// <summary>触发一次求解（面板按钮或可选热键共用）。边界防护统一在此。</summary>
    internal static void TryTrigger(bool place, bool asBlueprint)
    {
        // 边界：求解中拒绝一切触发（面板按钮绕过 Update 的 busy-return，必须在此加锁）
        var inst = Instance;
        if (inst._task != null)
        {
            Log.LogWarning("[ShieldPlanner] 求解中，已忽略本次触发（完成后可再次操作）");
            ShieldPlannerUI.ShowBanner("求解中，请等待完成后再操作", 5f);
            return;
        }
        var planet = GameMain.localPlanet;
        if (planet == null)
        {
            Log.LogWarning("[ShieldPlanner] 需在星球上触发（星系视图/太空不可用）");
            ShieldPlannerUI.ShowBanner("ShieldPlanner：需在星球上触发", 5f);
            return;
        }
        if (planet.type == EPlanetType.Gas)
        {
            Log.LogWarning("[ShieldPlanner] 气态星无法放置护盾");
            ShieldPlannerUI.ShowBanner("ShieldPlanner：气态星无法放置护盾", 5f);
            return;
        }
        Log.LogInfo($"[ShieldPlanner] {(place ? "代拍" : asBlueprint ? "蓝图" : "计划")}：" +
                    $"{(place ? "计算并放置" : asBlueprint ? "计算并生成粘贴蓝图" : "计算计划")}…");

        // 主线程快照（Unity API 只能在主线程访问）
        var opt = new PlannerOptions
        {
            FullShield = PluginConfig.FullShield.Value,
            AlphaDeg = PluginConfig.AlphaAuto.Value ? (double?)null : PluginConfig.AlphaDeg.Value,
            BlockVeins = PluginConfig.BlockVeins.Value,
            VeinInflateDeg = PluginConfig.VeinInflateDeg.Value,
            GridDeg = PluginConfig.GridDeg.Value,
            BlockInflateDeg = PluginConfig.BlockInflateDeg.Value,
        };
        var snap = ShieldPlannerRunner.Snapshot(opt);
        if (snap == null) return;
        LastSolveAlpha = snap.Alpha;   // 记录布局实际 α（诊断冗余判定口径）

        inst._taskPlanet = planet;
        inst._taskPlace = place;
        inst._taskAsBlueprint = asBlueprint;
        inst._taskExisting = new List<SVec3>(snap.InitialShields);
        inst._taskSnap = snap;
        inst._task = Task.Run(() => ShieldPlannerRunner.Compute(snap));
        ShieldPlannerUI.SetBusy(true);
        ShieldPlannerUI.ShowBanner(place ? "ShieldPlanner 求解中…（完成自动放置）" :
                                   asBlueprint ? "ShieldPlanner 求解中…（完成后打开蓝图粘贴）" :
                                   "ShieldPlanner 求解中…（仅计算，不放置）", 5f);
        Log.LogInfo("[ShieldPlanner] 后台计算中…（游戏不卡，完成后自动落地；求解中触发键已禁用）");
    }

    /// <summary>主线程落地：边界检查（场景一致性/建造变化/粘贴模式缓存）+ 放置或打开蓝图。</summary>
    private void LandResult()
    {
        var task = _task!;
        var planet = _taskPlanet!;
        var place = _taskPlace;
        var asBlueprint = _taskAsBlueprint;
        var existing = _taskExisting;
        var snap = _taskSnap;

        try
        {
            var outcome = task.Result;
            var dirs = outcome.Dirs;

            // 边界：求解期间离开星球/切存档/重进 → 结果丢弃
            if (GameMain.localPlanet != planet)
            {
                Log.LogWarning("[ShieldPlanner] 求解结果已丢弃：已离开目标星球（或切换存档）");
                ShieldPlannerUI.SetStatus("状态：求解结果已丢弃（已离开目标星球）");
                ShieldPlannerUI.ShowBanner("求解结果已丢弃：已离开目标星球", 6f);
                return;
            }

            // 边界：计算期间玩家手动建造 → 结果基于旧快照，提示（AddPrebuildData 失败计数兜底）
            if (snap != null && planet.factory != null)
            {
                var f = planet.factory;
                if (f.entityCursor != snap.EntityCursor || f.prebuildCursor != snap.PrebuildCursor)
                    Log.LogWarning($"[ShieldPlanner] 求解期间星球建造有变化（实体 {snap.EntityCursor}→{f.entityCursor}），" +
                                   "结果基于旧快照；冲突点会被自动跳过（AddPrebuildData 失败计数见落地日志）");
            }

            if (dirs.Count == 0)
            {
                if (outcome.CandidateCount == 0)
                {
                    Log.LogWarning("[ShieldPlanner] 无可用候选点（请调小建筑/矿脉避让缓冲后重试）");
                    ShieldPlannerUI.SetStatus("状态：无可用候选点（请调小建筑/矿脉避让缓冲后重试）");
                    ShieldPlannerUI.ShowBanner("无可用候选点：请调小建筑/矿脉避让缓冲后重试", 7f);
                }
                else
                {
                    Log.LogInfo("[ShieldPlanner] 当前已有护盾已满足目标覆盖，无需新增护盾");
                    ShieldPlannerUI.SetStatus("状态：当前已有护盾已满足覆盖，无需新增");
                    ShieldPlannerUI.ShowBanner("当前已有护盾已满足覆盖，无需新增", 6f);
                }
                return;
            }

            if (asBlueprint)
            {
                // 边界：玩家正处建造/粘贴模式 → 不强制插入，退出后自动打开
                if (PlayerInBuildMode())
                {
                    _pendingBlueprint = dirs;
                    _pendingPlanet = planet;
                    _pendingExisting = existing;
                    Log.LogInfo("[ShieldPlanner] 玩家正处建造/粘贴模式：蓝图已就绪，退出模式后自动打开粘贴预览");
                    ShieldPlannerUI.SetStatus($"状态：蓝图已就绪（{dirs.Count} 盾），退出建造模式后自动打开");
                    ShieldPlannerUI.ShowBanner("蓝图已就绪：退出建造/粘贴模式后自动打开", 8f);
                }
                else
                {
                    OpenPasteBlueprint(planet, dirs, existing);
                }
            }
            else
            {
                ShieldPlannerRunner.Finalize(planet, dirs, place, out int ok, out int fail, out int waterCount);
                string shaderTag = outcome.FullShield
                    ? $"预测满盾 {outcome.ExactFillRatio * 100:F2}%"
                    : $"预测防降落 {outcome.ExactDefenceRatio * 100:F2}%";
                if (place)
                {
                    string waterNote = waterCount > 0 ? $"（{waterCount} 处位于水面/低地需补地基）" : "";
                    ShieldPlannerUI.SetStatus($"代拍完成：成功 {ok}，失败 {fail}{waterNote} | {shaderTag}");
                    ShieldPlannerUI.ShowBanner($"代拍完成：成功 {ok}，失败 {fail}{waterNote} | {shaderTag}（充能后点「诊断」核验）", 8f);
                }
                else
                {
                    string tuneNote = (outcome.AddedCount > 0 || outcome.PrunedCount > 0)
                        ? $"（基础 {outcome.PlanACount}，+{outcome.AddedCount}/-{outcome.PrunedCount}）"
                        : "";
                    ShieldPlannerUI.SetStatus($"计划完成：建议新增 {dirs.Count} 盾{tuneNote} | {shaderTag}");
                    ShieldPlannerUI.ShowBanner($"计划完成：建议新增 {dirs.Count} 盾{tuneNote}，{shaderTag}（坐标已写入日志）", 8f);
                }
            }
        }
        catch (System.Exception e)
        {
            Log.LogError($"[ShieldPlanner] 求解失败: {e.Message}\n{e.StackTrace}");
            ShieldPlannerUI.SetStatus($"状态：求解出错（{e.Message}）");
            ShieldPlannerUI.ShowBanner("求解出错，请查看 BepInEx 日志", 6f);
        }
        finally
        {
            _task = null;
            _taskPlanet = null;
            _taskSnap = null;
            ShieldPlannerUI.SetBusy(false);
        }
    }

    /// <summary>玩家是否处于建造/粘贴/拆除等工具模式（activeTool 非空闲）。</summary>
    private static bool PlayerInBuildMode()
    {
        var act = GameMain.mainPlayer?.controller?.actionBuild;
        return act != null && act.activeTool != null && act.activeTool != act.noneTool;
    }

    /// <summary>用求解结果生成区域蓝图并打开粘贴模式（游戏原生处理地基/材料/检测）。</summary>
    private static void OpenPasteBlueprint(PlanetData planet, List<SVec3> dirs, List<SVec3>? existing)
    {
        var player = GameMain.mainPlayer;
        var bp = BlueprintBuilder.Build(planet, dirs, existing);
        if (bp == null)
        {
            Log.LogWarning("[ShieldPlanner] 无护盾点，无法生成蓝图");
            return;
        }
        player.controller.OpenBlueprintPasteMode(bp, "", true);
        int nRef = existing?.Count ?? 0;
        if (nRef > 0)
        {
            Log.LogInfo($"[ShieldPlanner] 已打开粘贴预览：{bp.buildings.Length} 个护盾（含 {nRef} 个已有盾作参考）。" +
                        "注意：多 area 全球蓝图经度相位跟随光标，无法与已有盾精确对齐——补洞请改用面板「代拍」按钮；" +
                        "若仍需粘贴蓝图，请将光标放在赤道附近并保持 0° 旋转（勿按 R），地基由游戏提示后按 Shift+F 补。");
            ShieldPlannerUI.SetStatus($"蓝图已打开：{dirs.Count} 新盾 + {nRef} 已有参考（补洞建议改用「代拍」）");
            ShieldPlannerUI.ShowBanner("已有盾补洞请改用「代拍」；蓝图需赤道附近 + 0° 旋转（勿按 R）", 8f);
        }
        else
        {
            Log.LogInfo($"[ShieldPlanner] 已打开全球蓝图粘贴：{bp.buildings.Length} 个护盾。" +
                        "请将光标放赤道（0° 纬线）附近 + 保持 0° 旋转（勿按 R），否则提示\"蓝图子区域被分割\"；" +
                        "地基由游戏提示后按 Shift+F 补。");
            ShieldPlannerUI.SetStatus($"全球蓝图已打开：共 {dirs.Count} 盾（赤道附近 + 0° 旋转粘贴，Shift+F 补地基）");
            ShieldPlannerUI.ShowBanner("全球蓝图粘贴：光标放赤道附近 + 保持 0° 旋转（勿按 R），地基按 Shift+F", 10f);
        }
    }
}

public static class PluginInfo
{
    public const string PLUGIN_GUID = "dsp.shieldplanner";
    public const string PLUGIN_NAME = "DSP ShieldPlanner";
    public const string PLUGIN_VERSION = "0.6.0";
}
