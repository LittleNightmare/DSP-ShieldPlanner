using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Placement;
using DSP.ShieldPlanner.Solver;
using UnityEngine;

namespace DSP.ShieldPlanner;

[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log = null!;

    private Task<List<SVec3>>? _task;
    private PlanetData? _taskPlanet;
    private bool _taskPlace;
    private bool _taskAsBlueprint;
    private List<SVec3>? _taskExisting;   // 已有护盾（对齐参考，蓝图模式用）
    private bool _taskReform;             // 蓝图自带地基开关
    private double _lastFill = -1.0;   // 上次 F12 的覆盖%（差值反推用）
    private int _lastCount = -1;       // 上次 F12 的护盾数

    private void Awake()
    {
        Log = Logger;
        Log.LogInfo($"[{PluginInfo.PLUGIN_NAME}] 加载成功 v{PluginInfo.PLUGIN_VERSION}");
    }

    private void Update()
    {
        // 后台任务完成 → 主线程落地
        if (_task != null)
        {
            if (_task.IsCompleted)
            {
                try
                {
                    var dirs = _task.Result;
                    if (_taskPlanet != null && dirs != null)
                    {
                        if (_taskAsBlueprint)
                            OpenPasteBlueprint(_taskPlanet, dirs, _taskExisting, _taskReform);
                        else
                            ShieldPlannerRunner.Finalize(_taskPlanet, dirs, _taskPlace);
                    }
                }
                catch (System.Exception e)
                {
                    Log.LogError($"[ShieldPlanner] 求解失败: {e.Message}\n{e.StackTrace}");
                }
                _task = null;
                _taskPlanet = null;
            }
            return;   // 计算中不响应新按键
        }

        if (GameMain.localPlanet == null) return;

        // 组合键避免与游戏/其他 mod 的 F 键冲突（F11 曾被占用导致隐藏 UI）
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!ctrl || !shift) return;

        if (Input.GetKeyDown(KeyCode.F9) || Input.GetKeyDown(KeyCode.F10) || Input.GetKeyDown(KeyCode.F11))
        {
            bool place = Input.GetKeyDown(KeyCode.F10);
            bool asBlueprint = Input.GetKeyDown(KeyCode.F11);
            var planet = GameMain.localPlanet;
            Log.LogInfo($"[ShieldPlanner] Ctrl+Shift+{(place ? "F10" : asBlueprint ? "F11" : "F9")}: " +
                        $"{(place ? "计算并放置" : asBlueprint ? "计算并生成粘贴蓝图" : "计算计划")}…");

            // 主线程快照（Unity API 只能在主线程访问）
            var opt = new PlannerOptions();
            var snap = ShieldPlannerRunner.Snapshot(opt);
            if (snap == null) return;

            _taskPlanet = planet;
            _taskPlace = place;
            _taskAsBlueprint = asBlueprint;
            _taskExisting = new List<SVec3>(snap.InitialShields);
            _taskReform = opt.BlueprintReform;
            _task = Task.Run(() => ShieldPlannerRunner.Compute(snap));
            Log.LogInfo("[ShieldPlanner] 后台计算中…（游戏不卡，完成后自动落地）");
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
                Log.LogInfo($"[ShieldPlanner] 塔1坐标=({h.x:F1},{h.y:F1},{h.z:F1}) 模长={hm:F1}, 场强w={h.w:F4} | " +
                            $"星球半径={GameMain.localPlanet.realRadius:F1}, 理论α(表面判定)={2 * System.Math.Asin(hm / (4 * GameMain.localPlanet.realRadius)) * 180 / System.Math.PI:F2}°");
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
                        $"_K={k:F4}（游戏材质参数）| 覆盖% {fill * 100:F4}% | 防御覆盖% {defCov * 100:F4}% | " +
                        $"总覆盖/N 反推 α ≈ {(alpha.HasValue ? alpha.Value.ToString("F3") : "数据不足")}°");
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
            if (alpha.HasValue)
                Log.LogInfo($"[ShieldPlanner] 建议求解 α：满盾模式可尝试 {alpha.Value:F1}°（保守减 0.5° = {(alpha.Value - 0.5):F1}°）");
        }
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
            Log.LogInfo("[ShieldPlanner] 注意：已有护盾的【补洞】请用 Ctrl+Shift+F10 代拍（绝对坐标，蓝图经度相位跟随光标无法对齐）。" +
                        "F11 蓝图仅用于全新铺设（无已有盾）：光标放赤道附近 + 保持 0° 旋转，否则提示\"子区域被分割\"。");
        else
            Log.LogInfo("[ShieldPlanner] 注意：全球蓝图粘贴——【光标放赤道（0° 纬线）附近】+【保持 0° 旋转（不按 R）】，" +
                        "否则提示\"蓝图子区域被分割\"。蓝图布局相对光标展开，经度位置由光标决定（覆盖全球无影响）。");
    }
}

public static class PluginInfo
{
    public const string PLUGIN_GUID = "dsp.shieldplanner";
    public const string PLUGIN_NAME = "DSP ShieldPlanner";
    public const string PLUGIN_VERSION = "0.3.0";
}
