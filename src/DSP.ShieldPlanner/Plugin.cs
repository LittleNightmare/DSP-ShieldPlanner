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
    private Task<List<SVec3>>? _task;
    private PlanetData? _taskPlanet;
    private bool _taskPlace;
    private bool _taskAsBlueprint;
    private List<SVec3>? _taskExisting;   // 已有护盾（对齐参考，蓝图模式用）
    private bool _taskReform;             // 蓝图自带地基开关
    private PlanSnapshot? _taskSnap;      // 快照副本（落地前对比建造变化用）
    private bool _pausedLogged;           // 暂停延迟落地只提示一次

    // F11 结果缓存：求解完成时玩家正处建造/粘贴模式 → 退出后自动打开粘贴
    private List<SVec3>? _pendingBlueprint;
    private PlanetData? _pendingPlanet;
    private List<SVec3>? _pendingExisting;
    private bool _pendingReform;

    private float _configSaveAt;          // 配置定时落盘（面板拖动时不高频写盘）

    private double _lastFill = -1.0;   // 上次 F12 的全球填充度（差值反推用）
    private int _lastCount = -1;       // 上次 F12 的护盾数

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
                // 求解中：F12 等触发键被禁用（本分支拦截），提示一声
                if (Input.GetKeyDown(KeyCode.F12))
                    Log.LogInfo("[ShieldPlanner] 求解中，F12 诊断暂不可用（完成后即可）");
                ShieldPlannerUI.SetBusy(true);
            }
            return;
        }

        // Idle：F11 结果缓存 → 玩家退出建造/粘贴模式后自动打开粘贴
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
                var reform = _pendingReform;
                _pendingBlueprint = null;
                OpenPasteBlueprint(planet, dirs, existing, reform);
            }
            else
            {
                ShieldPlannerUI.SetBusy(true);   // 等待期间保持按钮禁用（避免重复触发）
                return;
            }
        }
        ShieldPlannerUI.SetBusy(false);

        if (GameMain.localPlanet == null) return;

        // 组合键避免与游戏/其他 mod 的 F 键冲突（F11 曾被占用导致隐藏 UI）
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!ctrl || !shift) return;

        if (Input.GetKeyDown(KeyCode.F8))
        {
            ShieldPlannerUI.Toggle();
            return;
        }

        if (Input.GetKeyDown(KeyCode.F9) || Input.GetKeyDown(KeyCode.F10) || Input.GetKeyDown(KeyCode.F11))
        {
            bool place = Input.GetKeyDown(KeyCode.F10);
            bool asBlueprint = Input.GetKeyDown(KeyCode.F11);
            TryTrigger(place, asBlueprint);
            return;
        }

        // Ctrl+Shift+F12：读取官方覆盖% + 反推 α（真实数据，非猜测）
        // 注意：护盾充能分阶段（1.44GJ 启动低空/半透明，2.88GJ 支撑力100%），
        // 必须等充满（>2.88GJ，最好 8.64GJ）后测，否则 α 偏小。
        if (Input.GetKeyDown(KeyCode.F12))
        {
            var atf = ShieldInfo.GetATField();
            if (atf == null)
            {
                Log.LogWarning("[ShieldPlanner] F12: 无护盾系统数据");
                return;
            }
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
                // ⚠️ 不再输出"理论α(表面判定)"：该公式（2·asin(hm/(4R))）假设错误——
                // 实测 20 盾（面心需求 37.377°）游戏覆盖 100%，shader 判定半径远大于此公式
                Log.LogInfo($"[ShieldPlanner] 塔1坐标=({h.x:F1},{h.y:F1},{h.z:F1}) 模长={hm:F1}, 场强w={h.w:F4} | " +
                            $"星球半径={GameMain.localPlanet.realRadius:F1}");
            }
            if (atf.physicsMeshVertsOriginal != null && atf.physicsMeshVertsOriginal.Length > 0)
                Log.LogInfo($"[ShieldPlanner] 物理网格顶点[0]模长={atf.physicsMeshVertsOriginal[0].magnitude:F2}, 顶点数={atf.physicsMeshVertsOriginal.Length}");
            // 充能阶段判断（总能量池；bwiki：1.44GJ 启动低空，2.88GJ 支撑力100%）
            long e = atf.energy;
            string stage = e < 1_440_000_000L ? "未启动(<1.44GJ) ⚠️不可测"
                : e < 2_880_000_000L ? "低空护盾(1.44~2.88GJ) ⚠️α偏小"
                : e >= atf.energyMax - 1 ? "已充满 ✅可测"
                : "满支撑(≥2.88GJ) ✅可测";
            Log.LogInfo($"[ShieldPlanner] F12 实测：护盾塔 {n} 个 | 能量 {e / 1e9:F2}GJ/{atf.energyMax / 1e9:F2}GJ [{stage}] | " +
                        $"_K={k:F4}（游戏材质参数）| 全球填充度 {fill * 100:F4}%（充能） | 防御覆盖度 {defCov * 100:F4}% | " +
                        $"防御覆盖度/N 反推 α ≈ {(alpha.HasValue ? alpha.Value.ToString("F3") : "数据不足")}°");
            // 差值反推：与上次 F12 相比，fillRatio 增量 = 单塔净新增（更准，不受重叠低估）
            if (_lastFill >= 0 && fill > _lastFill && n > _lastCount)
            {
                double delta = fill - _lastFill;
                int added = n - _lastCount;
                double perTower = delta / added;
                if (perTower > 0.0 && perTower < 0.5)
                {
                    double cosA = 1.0 - 2.0 * perTower;
                    double alphaSingle = System.Math.Acos(cosA) * 180.0 / System.Math.PI;
                    Log.LogInfo($"[ShieldPlanner] 差值反推（新增 {added} 塔，单塔净覆盖 {perTower * 100:F3}%）→ " +
                                $"满盾 α ≈ {alphaSingle:F2}°（求解器建议值，保守减 0.5° = {alphaSingle - 0.5:F2}°）");
                }
            }
            _lastFill = fill;
            _lastCount = n;
            // 建议求解 α：仅在覆盖未达标（<99.9%）时提示——饱和（≥99.9%）时反推失真（重叠低估），
            // 输出 25.8° 这种假值会诱导用户把 α 调小 → 多放 20 个盾（2026-08-09 实测教训：
            // 干净星球 20 盾 α=38.05 布局游戏口径 100.0000%，α 公式无需修正）
            if (alpha.HasValue && fill < 0.999)
                Log.LogInfo($"[ShieldPlanner] 建议求解 α：满盾模式可尝试 {alpha.Value:F1}°（保守减 0.5° = {(alpha.Value - 0.5):F1}°）");
            else if (alpha.HasValue)
                Log.LogInfo($"[ShieldPlanner] 全球填充度 {fill * 100:F2}% 已达上限，α 反推因重叠低估失真，不再建议调整；" +
                            "求解 α=38.05°（R=200）经验证与游戏口径一致");
        }
    }

    /// <summary>触发一次求解（F9/F10/F11 或面板按钮共用）。边界防护统一在此。</summary>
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
        Log.LogInfo($"[ShieldPlanner] Ctrl+Shift+{(place ? "F10" : asBlueprint ? "F11" : "F9")}: " +
                    $"{(place ? "计算并放置" : asBlueprint ? "计算并生成粘贴蓝图" : "计算计划")}…");

        // 主线程快照（Unity API 只能在主线程访问）
        var opt = new PlannerOptions
        {
            FullShield = PluginConfig.FullShield.Value,
            AlphaDeg = PluginConfig.AlphaAuto.Value ? (double?)null : PluginConfig.AlphaDeg.Value,
            MinBuildSize = PluginConfig.MinBuildSize.Value,
            BlockVeins = PluginConfig.BlockVeins.Value,
            VeinInflateDeg = PluginConfig.VeinInflateDeg.Value,
            GridDeg = PluginConfig.GridDeg.Value,
            BlockInflateDeg = PluginConfig.BlockInflateDeg.Value,
            BlueprintReform = PluginConfig.BlueprintReform.Value,
        };
        var snap = ShieldPlannerRunner.Snapshot(opt);
        if (snap == null) return;

        inst._taskPlanet = planet;
        inst._taskPlace = place;
        inst._taskAsBlueprint = asBlueprint;
        inst._taskExisting = new List<SVec3>(snap.InitialShields);
        inst._taskReform = opt.BlueprintReform;
        inst._taskSnap = snap;
        inst._task = Task.Run(() => ShieldPlannerRunner.Compute(snap));
        ShieldPlannerUI.SetBusy(true);
        // ⚠️ 横幅文案必须区分模式：F9（仅计算）显示"完成自动落地"会误导用户以为要代拍（用户实测反馈）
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
        var reform = _taskReform;
        var snap = _taskSnap;

        try
        {
            var dirs = task.Result;

            // 边界：求解期间离开星球/切存档/重进 → 结果丢弃
            if (GameMain.localPlanet != planet)
            {
                Log.LogWarning("[ShieldPlanner] 求解结果已丢弃：已离开目标星球（或切换存档）");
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

            if (asBlueprint)
            {
                // 边界：玩家正处建造/粘贴模式 → 不强制插入，退出后自动打开
                if (PlayerInBuildMode())
                {
                    _pendingBlueprint = dirs;
                    _pendingPlanet = planet;
                    _pendingExisting = existing;
                    _pendingReform = reform;
                    Log.LogInfo("[ShieldPlanner] 玩家正处建造/粘贴模式：蓝图已就绪，退出模式后自动打开粘贴预览");
                    ShieldPlannerUI.ShowBanner("蓝图已就绪：退出建造/粘贴模式后自动打开", 8f);
                }
                else
                {
                    OpenPasteBlueprint(planet, dirs, existing, reform);
                }
            }
            else
            {
                ShieldPlannerRunner.Finalize(planet, dirs, place, out int ok, out int fail);
                // 放置完成提示（护盾还需充能，覆盖% 即时值无意义——用户实测定案：不弹验证弹完成）
                if (place)
                    ShieldPlannerUI.ShowBanner($"代拍完成：成功 {ok} 个，失败 {fail} 个（充能完成后 F12 查覆盖%）", 8f);
            }
        }
        catch (System.Exception e)
        {
            Log.LogError($"[ShieldPlanner] 求解失败: {e.Message}\n{e.StackTrace}");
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

    /// <summary>用求解结果生成区域蓝图并打开粘贴模式（游戏原生处理地基/材料/检测）。
    /// 已有护盾编入蓝图作为对齐参考（重叠被游戏跳过），玩家用预览重合对齐光标/旋转。</summary>
    private static void OpenPasteBlueprint(PlanetData planet, List<SVec3> dirs, List<SVec3>? existing, bool withReform)
    {
        var player = GameMain.mainPlayer;
        var center = new SVec3(player.transform.position.x, player.transform.position.y, player.transform.position.z);
        var bp = BlueprintBuilder.Build(planet, dirs, center, existing, withReform);
        if (bp == null)
        {
            Log.LogWarning("[ShieldPlanner] 无护盾点，无法生成蓝图");
            return;
        }
        player.controller.OpenBlueprintPasteMode(bp, "", true);
        int nRef = existing?.Count ?? 0;
        int nReform = bp.reformData?.rects?.Length ?? 0;
        Log.LogInfo($"[ShieldPlanner] 已打开粘贴模式：{bp.buildings.Length} 个护盾（含 {nRef} 个已有盾作对齐参考）| " +
                    $"地基模式：{(nReform > 0 ? $"自带（{nReform} 块 5×5）" : "游戏粘贴时补（提示后 Shift+F）")} | " +
                    $"对齐方法：移动光标+旋转(R)直到预览中【已有盾】与星球上真实护盾重合，新盾即落在缺口；" +
                    $"已有盾位置重叠会自动跳过（不重复放置）。材料不足会挂起后补");
        // 游戏机制限制（SnapTropic + GenerateAreaGratBoxByBPData 反编译）：
        // 多 area 蓝图锚点=光标，布局相对光标展开（经度相位跟随光标，无法绝对定位）；
        // 旋转（R）或光标高纬会触发"蓝图子区域被分割"。社区全球蓝图须在赤道附近粘贴。
        if (nRef > 0)
        {
            Log.LogInfo("[ShieldPlanner] 注意：已有护盾的【补洞】请用 Ctrl+Shift+F10 代拍（绝对坐标，蓝图经度相位跟随光标无法对齐）。" +
                        "F11 蓝图仅用于全新铺设（无已有盾）：光标放赤道附近 + 保持 0° 旋转，否则提示\"子区域被分割\"。");
            ShieldPlannerUI.ShowBanner("已有护盾补洞请用 F10 代拍；F11 仅全新铺设", 8f);
        }
        else
        {
            Log.LogInfo("[ShieldPlanner] 注意：全球蓝图粘贴——【光标放赤道（0° 纬线）附近】+【保持 0° 旋转（不按 R）】，" +
                        "否则提示\"蓝图子区域被分割\"。蓝图布局相对光标展开，经度位置由光标决定（覆盖全球无影响）。");
            ShieldPlannerUI.ShowBanner("全球蓝图粘贴：光标放赤道附近 + 保持 0° 旋转（不按 R）", 10f);
        }
    }
}

public static class PluginInfo
{
    public const string PLUGIN_GUID = "dsp.shieldplanner";
    public const string PLUGIN_NAME = "DSP ShieldPlanner";
    public const string PLUGIN_VERSION = "0.5.0";
}
