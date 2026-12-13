using BepInEx.Configuration;
using DSP.ShieldPlanner.GameData;
using UnityEngine;

namespace DSP.ShieldPlanner;

/// <summary>
/// 持久化配置（BepInEx ConfigEntry → cfg 文件）。
/// 界面在游戏内原生风格面板（Ctrl+Shift+F8）中修改，此处仅负责存取。
/// </summary>
public static class PluginConfig
{
    // —— 求解模式 ——
    /// <summary>true=满盾 100%（α 自动按星球半径）；false=防降落（7 盾，α≈52°）。</summary>
    public static ConfigEntry<bool> FullShield = null!;
    /// <summary>true=α 自动按星球半径计算（ComputeFullAlpha）；false=用下方手动值。</summary>
    public static ConfigEntry<bool> AlphaAuto = null!;
    /// <summary>手动 α 覆盖角（度）。</summary>
    public static ConfigEntry<float> AlphaDeg = null!;

    // —— 禁点 ——
    /// <summary>矿脉是否当禁点。</summary>
    public static ConfigEntry<bool> BlockVeins = null!;
    /// <summary>矿脉禁点膨胀（度）。</summary>
    public static ConfigEntry<float> VeinInflateDeg = null!;
    /// <summary>禁点膨胀（度）。</summary>
    public static ConfigEntry<float> BlockInflateDeg = null!;
    /// <summary>是否避让手动种植的装饰植被。</summary>
    public static ConfigEntry<bool> BlockPlantedVege = null!;
    /// <summary>代拍时是否自动为水面/低地护盾铺地基（委托游戏原生蓝图规则，消耗背包地基与沙土）。</summary>
    public static ConfigEntry<bool> AutoFoundation = null!;
    /// <summary>候选网格间隔（度，仅高级 cfg 调整，不在面板暴露）。</summary>
    public static ConfigEntry<float> GridDeg = null!;
    /// <summary>黑雾避让模式。</summary>
    public static ConfigEntry<DarkFogAvoidMode> DarkFogMode = null!;
    /// <summary>引怪模式额外安全余量（米）。</summary>
    public static ConfigEntry<float> DarkFogAggroMarginM = null!;

    // —— 快捷键（面板开关已由 CommonAPI 接入游戏「设置 → 按键」；F9/F10/F11/F12 默认不绑定，按需在 cfg [Hotkeys] 里绑定）——
    /// <summary>只计算计划（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyPlan = null!;
    /// <summary>计算并代拍（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyPlace = null!;
    /// <summary>计算并生成全球蓝图（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyBlueprint = null!;
    /// <summary>实测诊断（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyDiagnostic = null!;

    // —— 调试与排障导出 ——
    /// <summary>开启调试记录：求解时额外采集轨迹，并解锁面板「复制摘要」与「导出完整包」按钮。</summary>
    public static ConfigEntry<bool> DebugRecord = null!;

    public static void Init(ConfigFile config)
    {
        FullShield = config.Bind("Shield", "FullShield", true, "满盾 100%（true）或防降落 7 盾（false）");
        AlphaAuto = config.Bind("Shield", "AlphaAuto", true, "α 覆盖角自动按星球半径计算（true）；false 用 AlphaDeg 手动值");
        AlphaDeg = config.Bind("Shield", "AlphaDeg", 38.05f, "手动 α 覆盖角（度），AlphaAuto=false 时生效");

        BlockVeins = config.Bind("Block", "BlockVeins", true, "矿脉当禁点（默认开启：护盾不压矿脉，矿簇留待开采）");
        VeinInflateDeg = config.Bind("Block", "VeinInflateDeg", 1.5f, "矿脉禁点膨胀（度，有效范围 0.5°~5.0°）；矿簇由密集节点组成，膨胀圈互相叠成区域，1.5° 与建筑一致即可");
        BlockInflateDeg = config.Bind("Block", "BlockInflateDeg", 0.5f, "建筑额外留白（度，有效范围 0.0°~4.0°；已基于真实碰撞体精确避让，0.0° 即贴边不重叠）");
        BlockPlantedVege = config.Bind("Block", "BlockPlantedVege", true, "避开手动种植的装饰植被（默认开启：保护 0.10.35 造景植被，天然野生植被仍可覆盖）");
        AutoFoundation = config.Bind("Place", "AutoFoundation", true,
            "代拍自动铺地基（默认开启：委托游戏原生蓝图规则消耗背包地基与沙土，跟随当前地基样式；陆地平面与已铺区域不消耗）");
        GridDeg = config.Bind("Block", "GridDeg", 1.0f, "候选网格间隔（度，仅高级 cfg 调整，建议保持 1.0°）");
        DarkFogMode = config.Bind("Block", "DarkFogMode", DarkFogAvoidMode.Buildings,
            "黑雾避让模式：Ignore=无视，CoreOnly=仅避核心/地热坑，Buildings=避开黑雾建筑（默认），AggroRange=避开引怪/射程范围");
        DarkFogAggroMarginM = config.Bind("Block", "DarkFogAggroMarginM", 8.0f,
            "引怪模式额外安全余量（米，有效范围 0~40m，仅 AggroRange 模式生效）");

        HotkeyPlan = config.Bind("Hotkeys", "Plan",
            KeyboardShortcut.Empty,
            "只计算计划（默认不绑定；格式如 LeftControl + LeftShift + F9，留空=不绑定）");
        HotkeyPlace = config.Bind("Hotkeys", "Place",
            KeyboardShortcut.Empty,
            "计算并代拍（默认不绑定；格式如 LeftControl + LeftShift + F10）");
        HotkeyBlueprint = config.Bind("Hotkeys", "Blueprint",
            KeyboardShortcut.Empty,
            "计算并生成全球蓝图（默认不绑定；格式如 LeftControl + LeftShift + F11）");
        HotkeyDiagnostic = config.Bind("Hotkeys", "Diagnostic",
            KeyboardShortcut.Empty,
            "实测诊断（默认不绑定；格式如 LeftControl + LeftShift + F12）");

        DebugRecord = config.Bind("Debug", "DebugRecord", false,
            "开启调试记录：求解时额外采集轨迹，并解锁面板「复制摘要」与「导出完整包」按钮");
    }
}
