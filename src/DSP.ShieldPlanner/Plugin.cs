using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using CommonAPI;
using CommonAPI.Systems;
using CommonAPI.Systems.ModLocalization;
using DSP.ShieldPlanner.Diagnostics;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Placement;
using DSP.ShieldPlanner.Solver;
using DSP.ShieldPlanner.UI;
using HarmonyLib;
using UnityEngine;

namespace DSP.ShieldPlanner;

[BepInDependency(CommonAPIPlugin.GUID)]
[CommonAPISubmoduleDependency(nameof(CustomKeyBindSystem), nameof(LocalizationModule))]
[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log = null!;

    /// <summary>插件单例（面板按钮/内部方法取实例用）。</summary>
    public static Plugin Instance = null!;

    private Harmony? _harmony;
    private static PressKeyBind? _togglePanelKey;

    // —— 求解任务状态（UI 阶段状态机：Idle ↔ Computing，见 docs/TODO.md 边界安全定案）——
    private Task<PlanOutcome?>? _task;
    private CancellationTokenSource? _taskCts;
    private PlanetData? _taskPlanet;
    private bool _taskPlace;
    private bool _taskAsBlueprint;
    private List<SVec3>? _taskExisting;   // 已有护盾（对齐参考，蓝图模式用）
    private PlanSnapshot? _taskSnap;      // 快照副本（落地前对比建造变化用）
    private bool _pausedLogged;           // 暂停/界面遮挡延迟落地只提示一次
    private bool _awaitingFoundationConfirm; // 地基/沙土不足，等待玩家弹窗确认（方案 B）
    private UIMessageBox? _confirmDialog;  // 方案 B 的原生确认框引用（离开星球/退档时安全关闭）

    // 蓝图结果缓存：求解完成时玩家正处建造/粘贴模式 → 退出后自动打开粘贴
    private List<SVec3>? _pendingBlueprint;
    private PlanetData? _pendingPlanet;
    private List<SVec3>? _pendingExisting;

    private float _configSaveAt;          // 配置定时落盘（面板拖动时不高频写盘）

    private double _lastFill = -1.0;   // 上次诊断的全球填充度（差值反推用）
    private int _lastCount = -1;       // 上次诊断的护盾数
    private double _taskStartRealtime; // 本次求解启动时间（记录耗时供诊断对比）
    private LastSolveRecord? _lastSolve;

    /// <summary>最近一次求解实际使用的 α（诊断冗余判定用"真实罩子口径"，勿用反推值——反推在塔多时严重低估）。</summary>
    public static double LastSolveAlpha = -1.0;

    private void Awake()
    {
        Log = Logger;
        Instance = this;
        PluginConfig.Init(Config);
        Config.SaveOnConfigSet = false;   // 面板滑块拖动不逐帧写盘，改为定时 Save
        LocalizationModule.RegisterTranslation(
            "KEYToggleShieldPlannerPanel",
            "[ShieldPlanner] Toggle ShieldPlanner Panel",
            "[ShieldPlanner] 打开/关闭护盾规划面板",
            "[ShieldPlanner] Toggle ShieldPlanner Panel");
        _togglePanelKey = CustomKeyBindSystem.HasKeyBind("ToggleShieldPlannerPanel")
            ? CustomKeyBindSystem.GetKeyBind("ToggleShieldPlannerPanel")
            : CustomKeyBindSystem.RegisterKeyBindWithReturn<PressKeyBind>(new BuiltinKey
            {
                name = "ToggleShieldPlannerPanel",
                key = new CombineKey((int)KeyCode.F8, CombineKey.CTRL_COMB | CombineKey.SHIFT_COMB, ECombineKeyAction.OnceClick, false),
                conflictGroup = KeyBindConflict.MOVEMENT | KeyBindConflict.FLYING | KeyBindConflict.SAILING | KeyBindConflict.BUILD_MODE_1 | KeyBindConflict.KEYBOARD_KEYBIND,
                canOverride = true,
            });
        Log.LogInfo($"[ShieldPlanner] 已通过 CommonAPI 注册面板快捷键：id={_togglePanelKey.defaultBind.id}，默认={_togglePanelKey.defaultBind.key}");
        _harmony = new Harmony(PluginInfo.PLUGIN_GUID);
        _harmony.PatchAll(typeof(GameLifecycleHooks));
        Log.LogInfo($"[{PluginInfo.PLUGIN_NAME}] 加载成功 v{PluginInfo.PLUGIN_VERSION}（可在「设置 → 按键」自定义面板快捷键）");
    }

    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
        _togglePanelKey = null;
        CancelActiveTask("mod 卸载", showBanner: false);
        ClearPendingBlueprint(hideBanner: false);
        ResetDiagnosticCache();
        ShieldPlannerUI.OnModDestroy();
        Log.LogInfo("[ShieldPlanner] mod 卸载：未完成的结果已丢弃");
    }

    private static bool IsTogglePanelKeyDown()
        => _togglePanelKey != null && _togglePanelKey.keyValue;

    /// <summary>当前是否处于可交互的真实对局（排除主菜单演示、加载中、银河系视图及退档状态）。</summary>
    internal static bool IsInPlayableGame()
    {
        return GameMain.isRunning
            && !GameMain.isEnded
            && !GameMain.isLoading
            && !DSPGame.IsMenuDemo
            && !(UIRoot.instance != null && UIRoot.instance.uiMilkyWay != null && UIRoot.instance.uiMilkyWay.active)
            && GameMain.instance != null
            && !GameMain.instance.isMenuDemo
            && GameMain.data != null
            && GameMain.mainPlayer != null;
    }

    /// <summary>当前是否处于暂停菜单/星图/科技树/戴森球编辑器等全屏或遮挡界面。</summary>
    internal static bool IsInBlockingUI()
    {
        var uiGame = UIRoot.instance?.uiGame;
        if (uiGame == null) return true;
        return (uiGame.escMenu != null && uiGame.escMenu.active)
            || (uiGame.starmap != null && uiGame.starmap.active)
            || (uiGame.techTree != null && uiGame.techTree.active)
            || (uiGame.dysonEditor != null && uiGame.dysonEditor.active)
            || (uiGame.dashboard != null && uiGame.dashboard.active)
            || (uiGame.zScreen != null && uiGame.zScreen.active)
            || VFInput.inFullscreenGUI;
    }

    /// <summary>终止并丢弃当前后台求解任务（幂等；CancellationTokenSource 由任务续体释放）。</summary>
    private bool CancelActiveTask(string reason, bool showBanner, string? bannerText = null)
    {
        if (_task == null && _taskCts == null) return false;
        var cts = _taskCts;
        _taskCts = null;
        _task = null;
        _taskPlanet = null;
        _taskExisting = null;
        _taskSnap = null;
        _pausedLogged = false;
        try { cts?.Cancel(); } catch { }
        ShieldPlannerUI.SetBusy(false);
        ShieldPlannerUI.HideBannerIf(BannerTag.Solving);
        Log.LogInfo($"[ShieldPlanner] 已终止后台求解：{reason}");
        if (showBanner && IsInPlayableGame() && !string.IsNullOrEmpty(bannerText))
            ShieldPlannerUI.ShowBanner(bannerText!, 4f, BannerTag.General);
        return true;
    }

    /// <summary>清空地基/沙土不足的等待确认状态（幂等；同时关闭游戏原生确认框）。</summary>
    private bool ClearPendingFoundationConfirm()
    {
        bool had = _awaitingFoundationConfirm || _confirmDialog != null;
        _awaitingFoundationConfirm = false;
        var dlg = _confirmDialog;
        _confirmDialog = null;
        if (dlg != null)
        {
            try
            {
                if (UIMessageBox.TopMessage() == dlg)
                    UIMessageBox.CloseTopMessage();
            }
            catch { }
        }
        if (had) ShieldPlannerUI.SetBusy(false);
        return had;
    }

    /// <summary>清空待打开的蓝图缓存（幂等）。</summary>
    private bool ClearPendingBlueprint(bool hideBanner)
    {
        if (_pendingBlueprint == null) return false;
        _pendingBlueprint = null;
        _pendingPlanet = null;
        _pendingExisting = null;
        if (hideBanner)
            ShieldPlannerUI.HideBannerIf(BannerTag.PendingBlueprint);
        ShieldPlannerUI.SetBusy(false);
        return true;
    }

    private void ResetDiagnosticCache()
    {
        _lastFill = -1.0;
        _lastCount = -1;
        _lastSolve = null;
        LastSolveAlpha = -1.0;
    }

    internal static void OnGameSessionEnded(string reason)
    {
        var inst = Instance;
        if (inst == null) return;
        inst.CancelActiveTask(reason, showBanner: false);
        inst.ClearPendingBlueprint(hideBanner: false);
        inst.ClearPendingFoundationConfirm();
        inst.ResetDiagnosticCache();
        ShieldPlannerUI.ResetSessionUI();
    }

    internal static void OnGameSessionBegan()
    {
        var inst = Instance;
        if (inst == null) return;
        inst.CancelActiveTask("进入新对局清理", showBanner: false);
        inst.ClearPendingBlueprint(hideBanner: false);
        inst.ClearPendingFoundationConfirm();
        inst.ResetDiagnosticCache();
        ShieldPlannerUI.ResetSessionUI();
        ShieldPlannerUI.OnPlanetChanged();
    }

    internal static void OnLeavePlanet()
    {
        var inst = Instance;
        if (inst == null) return;
        bool cancelled = inst.CancelActiveTask("离开目标星球", showBanner: false);
        bool droppedBp = inst.ClearPendingBlueprint(hideBanner: false);
        inst.ClearPendingFoundationConfirm();
        inst.ResetDiagnosticCache();
        ShieldPlannerUI.HideBanner();
        ShieldPlannerUI.ResetStatus();
        ShieldPlannerUI.OnPlanetChanged();
        if (cancelled && IsInPlayableGame())
            ShieldPlannerUI.ShowBanner("已离开目标星球，护盾计算已取消", 4f, BannerTag.General);
        else if (droppedBp && IsInPlayableGame())
            ShieldPlannerUI.ShowBanner("已离开目标星球，待打开的蓝图已取消", 4f, BannerTag.General);
    }

    internal static void OnArrivePlanet(PlanetData? planet)
    {
        var inst = Instance;
        if (inst == null) return;
        if (inst._task != null && inst._taskPlanet != planet)
            inst.CancelActiveTask("切换至其他星球", showBanner: false);
        if (inst._pendingBlueprint != null && inst._pendingPlanet != planet)
            inst.ClearPendingBlueprint(hideBanner: true);
        inst.ClearPendingFoundationConfirm();
        inst.ResetDiagnosticCache();
        ShieldPlannerUI.HideBanner();
        ShieldPlannerUI.ResetStatus();
        ShieldPlannerUI.OnPlanetChanged();
    }

    internal static void OnBlueprintPasteClosed()
    {
        ShieldPlannerUI.HideBannerIf(BannerTag.BlueprintPaste);
    }

    internal static void OnEnterFullScreenUI()
    {
        ShieldPlannerUI.Close();
        ShieldPlannerUI.HideBannerIf(BannerTag.BlueprintPaste);
    }

    internal static void OnEnterMilkyWay()
    {
        ShieldPlannerUI.Close();
        ShieldPlannerUI.HideBanner();
    }

    internal static void OnPlayerKilled()
    {
        var inst = Instance;
        if (inst == null) return;
        ShieldPlannerUI.Close();
        bool cancelled = inst.CancelActiveTask("机甲已被摧毁", showBanner: false);
        bool droppedBp = inst.ClearPendingBlueprint(hideBanner: false);
        bool droppedConfirm = inst.ClearPendingFoundationConfirm();
        ShieldPlannerUI.HideBanner();
        if (cancelled || droppedBp || droppedConfirm)
            ShieldPlannerUI.ResetStatus();
    }

    private void Update()
    {
        // 配置定时落盘（SaveOnConfigSet=false 时手动保存）
        if (Time.time >= _configSaveAt)
        {
            _configSaveAt = Time.time + 2f;
            Config.Save();
        }

        if (!IsInPlayableGame())
        {
            CancelActiveTask("已离开对局", showBanner: false);
            ClearPendingBlueprint(hideBanner: true);
            ClearPendingFoundationConfirm();
            ShieldPlannerUI.Close();
            ShieldPlannerUI.HideBanner();
            return;
        }

        // 每帧驱动已打开的设置面板（Esc 关闭、状态计时、尺寸锁死）
        ShieldPlannerUI.Tick();

        // —— 后台任务分支（求解中：全部触发键禁用）——
        if (_task != null)
        {
            // 兜底一致性检查：若事件钩子未及拦截，立即终止求解
            if (GameMain.localPlanet != _taskPlanet || !GameMain.mainPlayer.isAlive)
            {
                if (CancelActiveTask("目标星球变化或机甲已摧毁", showBanner: false))
                    ShieldPlannerUI.ResetStatus();
                return;
            }

            if (_task.IsCompleted)
            {
                // 暂停（Esc）或蓝图模式遭遇全屏遮挡时延迟落地，恢复后再执行
                if (GameMain.isPaused || (_taskAsBlueprint && IsInBlockingUI()))
                {
                    if (!_pausedLogged)
                    {
                        _pausedLogged = true;
                        Log.LogInfo("[ShieldPlanner] 游戏暂停或全屏界面打开中，求解结果等待恢复后落地");
                    }
                    return;
                }
                _pausedLogged = false;
                LandResult();
            }
            else
            {
                // 求解中允许开关面板查看进度，但禁用诊断等动作热键
                if (!VFInput.inputing && !IsInBlockingUI())
                {
                    if (IsTogglePanelKeyDown())
                    {
                        ShieldPlannerUI.Toggle();
                        return;
                    }
                    if (PluginConfig.HotkeyDiagnostic.Value.IsDown())
                        Log.LogInfo("[ShieldPlanner] 求解中，诊断热键暂不可用（完成后即可）");
                }
                ShieldPlannerUI.SetBusy(true);
            }
            return;
        }

        // 地基/沙土不足：等待玩家在原生弹窗中确认（期间保持忙碌，拦截重复触发）
        if (_awaitingFoundationConfirm)
        {
            if (!IsInPlayableGame() || GameMain.localPlanet == null || GameMain.mainPlayer == null ||
                !GameMain.mainPlayer.isAlive)
            {
                ClearPendingFoundationConfirm();
                ShieldPlannerUI.ResetStatus();
            }
            else
            {
                ShieldPlannerUI.SetBusy(true);
                return;
            }
        }

        // Idle：蓝图结果缓存 → 玩家退出建造/粘贴模式后自动打开粘贴
        if (_pendingBlueprint != null)
        {
            if (_pendingPlanet == null || GameMain.localPlanet != _pendingPlanet || !GameMain.mainPlayer.isAlive)
            {
                ClearPendingBlueprint(hideBanner: true);
                ShieldPlannerUI.ResetStatus();
            }
            else if (!PlayerInBuildMode())
            {
                if (GameMain.isPaused || IsInBlockingUI())
                {
                    ShieldPlannerUI.SetBusy(true);
                    return;
                }
                var dirs = _pendingBlueprint;
                var planet = _pendingPlanet;
                var existing = _pendingExisting;
                ClearPendingBlueprint(hideBanner: true);
                OpenPasteBlueprint(planet, dirs, existing);
            }
            else
            {
                ShieldPlannerUI.SetBusy(true);   // 等待期间保持按钮禁用（避免重复触发）
                return;
            }
        }
        ShieldPlannerUI.SetBusy(false);

        if (VFInput.inputing || IsInBlockingUI() || !GameMain.mainPlayer.isAlive)
            return;

        if (GameMain.localPlanet == null)
        {
            // 离开星球后若面板仍开着，允许按开关热键关闭（但不允许在太空新开面板）
            if (ShieldPlannerUI.IsOpen && IsTogglePanelKeyDown())
                ShieldPlannerUI.Toggle();
            return;
        }

        // 面板开关（默认绑定）
        if (IsTogglePanelKeyDown())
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

    /// <summary>轻量实测诊断（日常按钮或诊断热键）：读官方指标 + 仿真校核，不修改剪贴板，不写入文件。</summary>
    internal static void RunDiagnostic()
    {
        if (!TryGetDiagnosticTarget(requireDebugRecord: false, out var curPlanet))
            return;
        var atf = ShieldInfo.GetATField();
        var inst = Instance;
        var diag = DiagnosticReportBuilder.RunLightDiagnostic(curPlanet, atf, ref inst._lastFill, ref inst._lastCount);
        ShieldPlannerUI.SetStatus(diag.Summary);
        ShieldPlannerUI.ShowBanner(diag.Summary, 7f);
    }

    /// <summary>复制紧凑排障摘要到剪贴板（约 1.5~3 KB，直接 Ctrl+V 贴入 Issue；不写入磁盘）。</summary>
    internal static void RunCopyDiagnosticSummary()
    {
        if (!TryGetDiagnosticTarget(requireDebugRecord: true, out var curPlanet))
            return;
        var atf = ShieldInfo.GetATField();
        var inst = Instance;
        var diag = DiagnosticReportBuilder.CopyCompactSummary(
            curPlanet, atf, inst._lastSolve, ref inst._lastFill, ref inst._lastCount);
        ShieldPlannerUI.SetStatus(diag.Summary);
        ShieldPlannerUI.ShowBanner(diag.Summary, 7f);
    }

    /// <summary>导出完整排障复现包（单个 .zip，含 report.md 与 snapshot.json.gz，不改动剪贴板）。</summary>
    internal static void RunExportFullDiagnosticBundle()
    {
        if (!TryGetDiagnosticTarget(requireDebugRecord: true, out var curPlanet))
            return;
        var atf = ShieldInfo.GetATField();
        var inst = Instance;
        var diag = DiagnosticReportBuilder.ExportFullBundle(
            curPlanet, atf, inst._lastSolve, ref inst._lastFill, ref inst._lastCount);
        ShieldPlannerUI.SetStatus(diag.Summary);
        ShieldPlannerUI.ShowBanner(diag.Summary, 8f);
    }

    private static bool TryGetDiagnosticTarget(bool requireDebugRecord, out PlanetData planet)
    {
        planet = null!;
        if (!IsInPlayableGame())
        {
            Log.LogWarning("[ShieldPlanner] 未处于有效对局中，不可执行诊断");
            return false;
        }
        if (Instance._task != null || Instance._awaitingFoundationConfirm)
        {
            Log.LogInfo("[ShieldPlanner] 求解或等待确认中，暂不可诊断（完成后即可）");
            ShieldPlannerUI.ShowBanner("求解或等待确认中，请完成后重试", 5f);
            return false;
        }
        if (requireDebugRecord && !PluginConfig.DebugRecord.Value)
        {
            Log.LogWarning("[ShieldPlanner] 请先勾选面板「调试记录」后再导出排障报告");
            ShieldPlannerUI.ShowBanner("请先勾选「调试记录」再导出排障报告", 5f);
            return false;
        }
        var curPlanet = GameMain.localPlanet;
        if (curPlanet == null || curPlanet.type == EPlanetType.Gas)
        {
            string msg = curPlanet == null ? "需在星球上执行诊断" : "气态行星无护盾系统";
            Log.LogWarning($"[ShieldPlanner] 诊断：{msg}");
            ShieldPlannerUI.ShowBanner($"ShieldPlanner：{msg}", 5f);
            ShieldPlannerUI.SetStatus($"状态：{msg}");
            return false;
        }
        planet = curPlanet;
        return true;
    }

    // Nebula 是可选模组。通过它公开的会话属性区分已安装和正在联机，
    // 避免单机新增硬依赖。若联机组件加载不完整，宁可只预览，也不写本地工厂。
    internal static bool RequiresBlueprintPreview()
    {
        var plugins = BepInEx.Bootstrap.Chainloader.PluginInfos;
        if (!plugins.ContainsKey("dsp.nebula-multiplayer")) return false;
        try
        {
            return !plugins.TryGetValue("dsp.nebula-multiplayer-api", out var api)
                || api.Instance?.GetType().GetProperty("IsMultiplayerActive")?.GetValue(null) is not false;
        }
        catch (Exception e)
        {
            Log.LogWarning($"[ShieldPlanner] 无法读取 Nebula 会话，仅使用蓝图预览：{e.Message}");
            return true;
        }
    }

    /// <summary>触发一次求解（面板按钮或可选热键共用）。边界防护统一在此。</summary>
    internal static void TryTrigger(bool place, bool asBlueprint)
    {
        if (!IsInPlayableGame())
        {
            Log.LogWarning("[ShieldPlanner] 未处于有效对局中，不可触发");
            return;
        }
        if (!GameMain.mainPlayer.isAlive)
        {
            Log.LogWarning("[ShieldPlanner] 机甲已被摧毁，无法规划");
            ShieldPlannerUI.ShowBanner("ShieldPlanner：机甲已被摧毁，无法规划", 5f);
            return;
        }
        // 边界：求解中拒绝一切触发（面板按钮绕过 Update 的 busy-return，必须在此加锁）
        var inst = Instance;
        if (inst._task != null)
        {
            Log.LogWarning("[ShieldPlanner] 求解中，已忽略本次触发（完成后可再次操作）");
            ShieldPlannerUI.ShowBanner("求解中，请等待完成后再操作", 5f);
            return;
        }
        if (inst._awaitingFoundationConfirm)
        {
            Log.LogWarning("[ShieldPlanner] 等待地基确认中，已忽略本次触发");
            ShieldPlannerUI.ShowBanner("请先处理地基确认弹窗", 5f);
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
        if (planet.factory == null || !planet.factoryLoaded)
        {
            Log.LogWarning("[ShieldPlanner] 当前星球工厂尚未加载完成");
            ShieldPlannerUI.ShowBanner("ShieldPlanner：当前星球工厂尚未加载完成", 5f);
            return;
        }
        if (place && RequiresBlueprintPreview())
        {
            place = false;
            asBlueprint = true;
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
            DarkFogMode = PluginConfig.DarkFogMode.Value,
            DarkFogAggroMarginM = PluginConfig.DarkFogAggroMarginM.Value,
            BlockPlantedVege = PluginConfig.BlockPlantedVege.Value,
        };
        var snap = ShieldPlannerRunner.Snapshot(opt);
        if (snap == null) return;
        LastSolveAlpha = snap.Alpha;   // 记录布局实际 α（诊断冗余判定口径）

        var cts = new CancellationTokenSource();
        var token = cts.Token;
        inst._taskPlanet = planet;
        inst._taskPlace = place;
        inst._taskAsBlueprint = asBlueprint;
        inst._taskExisting = new List<SVec3>(snap.InitialShields);
        inst._taskSnap = snap;
        inst._taskCts = cts;
        inst._taskStartRealtime = Time.realtimeSinceStartup;
        var task = Task.Run<PlanOutcome?>(() =>
        {
            try
            {
                return ShieldPlannerRunner.Compute(snap, token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }, token);
        task.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
        inst._task = task;
        ShieldPlannerUI.SetBusy(true);
        ShieldPlannerUI.ShowBanner(place ? "ShieldPlanner 求解中…（完成自动放置）" :
                                   asBlueprint ? "ShieldPlanner 求解中…（完成后打开蓝图粘贴）" :
                                   "ShieldPlanner 求解中…（仅计算，不放置）", 5f, BannerTag.Solving);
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
        double elapsedSec = Math.Max(0.0, Time.realtimeSinceStartup - _taskStartRealtime);

        try
        {
            ShieldPlannerUI.HideBannerIf(BannerTag.Solving);
            if (task.IsCanceled) return;
            var outcome = task.GetAwaiter().GetResult();
            if (outcome == null) return;
            var dirs = outcome.Dirs;

            // 边界：求解期间离开星球/切存档/重进 → 结果丢弃
            if (!IsInPlayableGame() || GameMain.localPlanet != planet || planet.factory == null)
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

            // 求解异步完成。若期间已进入联机，不能再走直接写预建或自动铺地基的路径。
            if (asBlueprint || (place && RequiresBlueprintPreview()))
            {
                RecordLastSolve(planet, "蓝图", snap, outcome);
                // 边界：玩家正处建造/粘贴模式 → 不强制插入，退出后自动打开
                if (PlayerInBuildMode())
                {
                    _pendingBlueprint = dirs;
                    _pendingPlanet = planet;
                    _pendingExisting = existing;
                    Log.LogInfo("[ShieldPlanner] 玩家正处建造/粘贴模式：蓝图已就绪，退出模式后自动打开粘贴预览");
                    ShieldPlannerUI.SetStatus($"状态：蓝图已就绪（{dirs.Count} 盾），退出建造模式后自动打开");
                    ShieldPlannerUI.ShowBanner("蓝图已就绪：退出建造/粘贴模式后自动打开", 8f, BannerTag.PendingBlueprint);
                }
                else
                {
                    OpenPasteBlueprint(planet, dirs, existing);
                }
            }
            else
            {
                bool avoidVege = snap?.BlockPlantedVege ?? PluginConfig.BlockPlantedVege.Value;
                List<Vector3>? vegeNoCollider = null;
                if (avoidVege && snap != null && snap.PlantedVegeNoColliderPositions.Length > 0)
                {
                    var src = snap.PlantedVegeNoColliderPositions;
                    vegeNoCollider = new List<Vector3>(src.Length);
                    for (int i = 0; i < src.Length; i++)
                        vegeNoCollider.Add(new Vector3(src[i].X, src[i].Y, src[i].Z));
                }

                if (!place)
                {
                    ShieldPlannerRunner.Finalize(planet, dirs, false, out int okPlan, out int failPlan,
                        out int waterPlan,
                        snap?.DarkFogMode ?? PluginConfig.DarkFogMode.Value,
                        snap?.DarkFogAggroMarginM ?? PluginConfig.DarkFogAggroMarginM.Value,
                        false, null);
                    RecordLastSolve(planet, "计划", snap, outcome, false, okPlan, failPlan, waterPlan, elapsedSec);
                    string shaderTagPlan = outcome.FullShield
                        ? $"预测满盾 {outcome.ExactFillRatio * 100:F2}%"
                        : $"预测防降落 {outcome.ExactDefenceRatio * 100:F2}%";
                    string tuneNote = (outcome.AddedCount > 0 || outcome.PrunedCount > 0)
                        ? $"（基础 {outcome.PlanACount}，+{outcome.AddedCount}/-{outcome.PrunedCount}）"
                        : "";
                    ShieldPlannerUI.SetStatus($"计划完成：建议新增 {dirs.Count} 盾{tuneNote} | {shaderTagPlan}");
                    ShieldPlannerUI.ShowBanner($"计划完成：建议新增 {dirs.Count} 盾{tuneNote}，{shaderTagPlan}（坐标已写入日志）", 8f);
                }
                else
                {
                    // 阶段 1：解析最终可放置格点（避让 + 同批互不重叠）
                    var factory = planet.factory;
                    if (factory == null) return;
                    var resolved = ShieldPlannerRunner.ResolvePlacementPositions(factory, planet, dirs,
                        snap?.DarkFogMode ?? PluginConfig.DarkFogMode.Value,
                        snap?.DarkFogAggroMarginM ?? PluginConfig.DarkFogAggroMarginM.Value,
                        avoidVege, vegeNoCollider, out int resolveFail);

                    if (resolved.Count == 0)
                    {
                        Log.LogWarning($"[ShieldPlanner] 全部 {dirs.Count} 个候选点均无法放置（被占用/禁区）");
                        ShieldPlannerUI.SetStatus($"状态：代拍失败，{dirs.Count} 个候选点均无法放置");
                        ShieldPlannerUI.ShowBanner("代拍失败：候选点均被占用或处于禁区，请调小避让缓冲", 8f);
                        return;
                    }

                    if (snap != null)
                    {
                        int postPatched = ShieldPlannerRunner.VerifyAndPatchResolvedPositions(
                            factory, planet, snap, outcome, resolved,
                            snap.DarkFogMode, snap.DarkFogAggroMarginM, avoidVege, vegeNoCollider);
                        if (postPatched > 0)
                            outcome.AddedCount += postPatched;
                    }

                    // 阶段 2：委托游戏原生流程自动铺地基（仅开启时）
                    bool autoFoundation = PluginConfig.AutoFoundation.Value;
                    var player = GameMain.mainPlayer;
                    FoundationPaveResult? paveResult = null;
                    if (autoFoundation && player != null)
                        paveResult = FoundationPaver.TryPaveNative(planet, factory, player, resolved);

                    bool needConfirm = paveResult.HasValue && paveResult.Value.InsufficientMaterials;

                    if (!needConfirm)
                    {
                        var report = ShieldPlannerRunner.ExecuteResolvedPlacement(planet, resolved, resolveFail,
                            avoidVege, paveResult);
                        CompletePlacement(planet, snap, outcome, report, elapsedSec);
                    }
                    else
                    {
                        // 方案 B：游戏判定材料不足时弹一次原生确认框
                        BeginFoundationConfirm(planet, snap, outcome, resolved, resolveFail, avoidVege, elapsedSec);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            Log.LogInfo("[ShieldPlanner] 后台求解已取消");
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
            _taskCts = null;
            _taskPlanet = null;
            _taskExisting = null;
            _taskSnap = null;
            _pausedLogged = false;
            if (!_awaitingFoundationConfirm)
                ShieldPlannerUI.SetBusy(false);
        }
    }

    private void RecordLastSolve(PlanetData planet, string actionName, PlanSnapshot? snap, PlanOutcome outcome,
        bool hasPlacement = false, int placedOk = 0, int placedFail = 0, int waterCount = 0,
        double elapsedSec = -1.0)
    {
        if (!PluginConfig.DebugRecord.Value)
        {
            _lastSolve = null;
            return;
        }

        var existingGame = snap != null && snap.InitialShields.Length > 0
            ? new SVec3[snap.InitialShields.Length]
            : Array.Empty<SVec3>();
        if (snap != null)
        {
            for (int i = 0; i < snap.InitialShields.Length; i++)
                existingGame[i] = ShieldPlannerRunner.SolverToGameSv(snap.InitialShields[i]);
        }
        var newGame = new List<SVec3>(outcome.Dirs.Count);
        foreach (var d in outcome.Dirs)
            newGame.Add(ShieldPlannerRunner.SolverToGameSv(d));

        _lastSolve = new LastSolveRecord
        {
            Planet = planet,
            ActionName = actionName,
            FullShield = outcome.FullShield,
            Alpha = outcome.Alpha,
            ElapsedSec = elapsedSec >= 0.0
                ? elapsedSec
                : Math.Max(0.0, Time.realtimeSinceStartup - _taskStartRealtime),
            CandidateCount = outcome.CandidateCount,
            ExistingCount = outcome.ExistingCount,
            PlanACount = outcome.PlanACount,
            AddedCount = outcome.AddedCount,
            PrunedCount = outcome.PrunedCount,
            FinalNewCount = outcome.Dirs.Count,
            PredictedFill = outcome.ExactFillRatio,
            PredictedDef = outcome.ExactDefenceRatio,
            HasPlacement = hasPlacement,
            PlacedOk = placedOk,
            PlacedFail = placedFail,
            WaterCount = waterCount,
            ExistingDirs = existingGame,
            NewDirs = newGame,
        };
    }

    /// <summary>代拍落地完成：统一汇报（含自动铺地基消耗）并记录调试轨迹。</summary>
    private void CompletePlacement(PlanetData planet, PlanSnapshot? snap, PlanOutcome outcome,
        PlacementReport report, double elapsedSec)
    {
        RecordLastSolve(planet, "代拍", snap, outcome, true, report.Ok, report.Fail, report.WaterCount, elapsedSec);
        string shaderTag = outcome.FullShield
            ? $"预测满盾 {outcome.ExactFillRatio * 100:F2}%"
            : $"预测防降落 {outcome.ExactDefenceRatio * 100:F2}%";

        string sandNote = report.NetSandDelta < 0
            ? $"，耗沙土 {-report.NetSandDelta}"
            : report.NetSandDelta > 0 ? $"，获沙土 +{report.NetSandDelta}" : "";
        string foundationNote;
        if (report.FoundationPaved)
        {
            foundationNote = $"（已自动铺地基：耗地基 {report.FoundationsUsed}{sandNote}" +
                (report.WaterCount > 0 ? $"，另有 {report.WaterCount} 处需手动补）" : "）");
        }
        else
        {
            foundationNote = report.WaterCount > 0 ? $"（{report.WaterCount} 处位于水面/低地需补地基）" : "";
        }

        ShieldPlannerUI.SetStatus($"代拍完成：成功 {report.Ok}，失败 {report.Fail}{foundationNote} | {shaderTag}");
        ShieldPlannerUI.ShowBanner($"代拍完成：成功 {report.Ok}，失败 {report.Fail}{foundationNote} | {shaderTag}（充能后点「诊断」核验）", 8f);
    }

    /// <summary>
    /// 方案 B：游戏原生判定地基或沙土不足时弹一次确认框。
    /// 确认后不铺地基、直接放置全部护盾预建造；取消则本次零修改。
    /// </summary>
    private void BeginFoundationConfirm(PlanetData planet, PlanSnapshot? snap, PlanOutcome outcome,
        List<Vector3> resolved, int resolveFail, bool avoidVege, double elapsedSec)
    {
        _awaitingFoundationConfirm = true;
        ShieldPlannerUI.SetBusy(true);

        var mainPlayer = GameMain.mainPlayer;
        int bagFoundations = mainPlayer?.package?.GetItemCount(FoundationPaver.FoundationItemId) ?? 0;
        int handFoundations = mainPlayer != null && mainPlayer.inhandItemId == FoundationPaver.FoundationItemId
            ? mainPlayer.inhandItemCount : 0;
        long sandCount = mainPlayer?.sandCount ?? 0;
        string msg =
            "游戏原生检测地基或沙土不足，本次未能自动铺地基。\n" +
            $"当前地基：背包 {bagFoundations} 块" +
            (handFoundations > 0 ? $" + 手持 {handFoundations} 块（手持不计入）" : "") +
            $" | 当前沙土：{sandCount}\n\n" +
            $"共 {resolved.Count} 座护盾待放置，其中位于水面/低地的需后续手动补地基。\n\n" +
            "点「继续代拍」：不铺地基，直接放置全部护盾预建造。\n" +
            "点「取消」或按 Esc：本次不放置任何护盾。";

        Log.LogInfo("[ShieldPlanner] 游戏原生判定地基/沙土不足，等待玩家确认：" +
                    $"涉及 {resolved.Count} 座护盾");
        ShieldPlannerUI.SetStatus("状态：地基或沙土不足（游戏原生判定），等待确认…");

        void FinishConfirm()
        {
            _awaitingFoundationConfirm = false;
            _confirmDialog = null;
            ShieldPlannerUI.SetBusy(false);
        }

        void OnCancel()
        {
            if (!_awaitingFoundationConfirm) return;
            FinishConfirm();
            Log.LogInfo("[ShieldPlanner] 玩家取消：本次代拍未铺地基、未放置任何护盾");
            ShieldPlannerUI.SetStatus("状态：已取消代拍（地基或沙土不足）");
            ShieldPlannerUI.ShowBanner("已取消代拍：地基或沙土不足", 6f);
        }

        void OnConfirm()
        {
            if (!_awaitingFoundationConfirm) return;
            FinishConfirm();
            if (RequiresBlueprintPreview())
            {
                ShieldPlannerUI.SetStatus("已进入联机，请重新生成蓝图预览");
                return;
            }
            if (!IsInPlayableGame() || GameMain.localPlanet != planet || planet.factory == null ||
                GameMain.mainPlayer == null || !GameMain.mainPlayer.isAlive)
            {
                Log.LogWarning("[ShieldPlanner] 确认代拍时已离开目标星球（或机甲已摧毁），结果已丢弃");
                ShieldPlannerUI.SetStatus("状态：代拍结果已丢弃（已离开目标星球）");
                ShieldPlannerUI.ShowBanner("代拍结果已丢弃：已离开目标星球", 6f);
                return;
            }
            try
            {
                // 确认后不铺地基，直接放置护盾预建造
                var report = ShieldPlannerRunner.ExecuteResolvedPlacement(planet, resolved, resolveFail,
                    avoidVege, null);
                CompletePlacement(planet, snap, outcome, report, elapsedSec);
            }
            catch (Exception e)
            {
                Log.LogError($"[ShieldPlanner] 确认后放置失败: {e.Message}\n{e.StackTrace}");
                ShieldPlannerUI.SetStatus($"状态：放置出错（{e.Message}）");
                ShieldPlannerUI.ShowBanner("放置出错，请查看 BepInEx 日志", 6f);
            }
        }

        try
        {
            _confirmDialog = UIMessageBox.Show("护盾代拍：地基或沙土不足", msg,
                "取消", "继续代拍", UIMessageBox.WARNING, OnCancel, OnConfirm);
        }
        catch (Exception e)
        {
            FinishConfirm();
            Log.LogError($"[ShieldPlanner] 无法弹出地基确认框: {e.Message}\n{e.StackTrace}");
            ShieldPlannerUI.SetStatus("状态：无法弹出确认框，本次代拍已取消");
            ShieldPlannerUI.ShowBanner("无法弹出确认框，本次代拍已取消（请查看日志）", 6f);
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
        if (player == null || player.controller == null) return;
        // 已有盾已参与求解。全球蓝图随光标旋转，联机时不能再将这些参考点作为新建筑提交。
        bool online = RequiresBlueprintPreview();
        if (online) existing = null;
        var bp = BlueprintBuilder.Build(planet, dirs, existing);
        if (bp == null)
        {
            Log.LogWarning("[ShieldPlanner] 无护盾点，无法生成蓝图");
            return;
        }
        player.controller.OpenBlueprintPasteMode(bp, "", true);
        if (player.controller.actionBuild?.blueprintMode != EBlueprintMode.Paste)
        {
            Log.LogWarning("[ShieldPlanner] 未能进入蓝图粘贴模式（可能尚未解锁蓝图科技）");
            ShieldPlannerUI.SetStatus("状态：未能进入蓝图粘贴模式（请确认已解锁蓝图科技，或改用「代拍」）");
            ShieldPlannerUI.ShowBanner("无法打开蓝图粘贴（请确认已解锁蓝图科技，或改用「代拍」）", 6f);
            return;
        }
        if (online)
        {
            ShieldPlannerUI.SetStatus($"联机蓝图预览：新增 {dirs.Count} 盾，请核对落点后确认，Esc 取消");
            ShieldPlannerUI.ShowBanner("联机仅预览新增盾：光标靠近赤道，保持 0° 旋转。确认后由游戏建造，Esc 取消", 8f, BannerTag.BlueprintPaste);
            return;
        }
        int nRef = existing?.Count ?? 0;
        if (nRef > 0)
        {
            Log.LogInfo($"[ShieldPlanner] 已打开粘贴预览：{bp.buildings.Length} 个护盾（含 {nRef} 个已有盾作参考）。" +
                        "注意：多 area 全球蓝图经度相位跟随光标，无法与已有盾精确对齐——补洞请改用面板「代拍」按钮；" +
                        "若仍需粘贴蓝图，请将光标放在赤道附近并保持 0° 旋转（勿按 R），地基由游戏提示后按 Shift+F 补。");
            ShieldPlannerUI.SetStatus($"蓝图已打开：{dirs.Count} 新盾 + {nRef} 已有参考（补洞建议改用「代拍」）");
            ShieldPlannerUI.ShowBanner("已有盾补洞请改用「代拍」；蓝图需赤道附近 + 0° 旋转（勿按 R）", 8f, BannerTag.BlueprintPaste);
        }
        else
        {
            Log.LogInfo($"[ShieldPlanner] 已打开全球蓝图粘贴：{bp.buildings.Length} 个护盾。" +
                        "请将光标放赤道（0° 纬线）附近 + 保持 0° 旋转（勿按 R），否则提示\"蓝图子区域被分割\"；" +
                        "地基由游戏提示后按 Shift+F 补。");
            ShieldPlannerUI.SetStatus($"全球蓝图已打开：共 {dirs.Count} 盾（赤道附近 + 0° 旋转粘贴，Shift+F 补地基）");
            ShieldPlannerUI.ShowBanner("全球蓝图粘贴：光标放赤道附近 + 保持 0° 旋转（勿按 R），地基按 Shift+F", 10f, BannerTag.BlueprintPaste);
        }
    }
}

public static class PluginInfo
{
    public const string PLUGIN_GUID = "dsp.shieldplanner";
    public const string PLUGIN_NAME = "DSP ShieldPlanner";
    public const string PLUGIN_VERSION = "0.9.1";
}
