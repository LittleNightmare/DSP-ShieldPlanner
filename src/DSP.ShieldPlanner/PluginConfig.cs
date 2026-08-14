using BepInEx.Configuration;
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
    /// <summary>建筑禁点最小占地（1=全部含传送带/分拣器/电线杆；2/3=只算中型以上）。</summary>
    public static ConfigEntry<int> MinBuildSize = null!;
    /// <summary>矿脉是否当禁点。</summary>
    public static ConfigEntry<bool> BlockVeins = null!;
    /// <summary>矿脉禁点膨胀（度）。</summary>
    public static ConfigEntry<float> VeinInflateDeg = null!;
    /// <summary>禁点膨胀（度）。</summary>
    public static ConfigEntry<float> BlockInflateDeg = null!;
    /// <summary>候选网格间隔（度）。</summary>
    public static ConfigEntry<float> GridDeg = null!;

    // —— 蓝图与放置 ——
    /// <summary>蓝图自带地基（全球蓝图下游戏机制不兼容，恒降级为 false，见 TODO）。</summary>
    public static ConfigEntry<bool> BlueprintReform = null!;
    // 已移除 AutoVerify（F10 代拍后自动验证覆盖%）：护盾需充能，即时覆盖%无意义——用户实测定案改为完成提示横幅。

    // —— 快捷键（默认只绑 F8 面板；F9/F10/F11/F12 默认不绑定，按需在 cfg [Hotkeys] 里绑定）——
    /// <summary>打开/关闭设置面板（默认 Ctrl+Shift+F8，唯一默认绑定——其余功能都靠面板按钮）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyTogglePanel = null!;
    /// <summary>只计算计划（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyPlan = null!;
    /// <summary>计算并代拍（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyPlace = null!;
    /// <summary>计算并生成全球蓝图（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyBlueprint = null!;
    /// <summary>实测诊断（默认不绑定）。</summary>
    public static ConfigEntry<KeyboardShortcut> HotkeyDiagnostic = null!;

    public static void Init(ConfigFile config)
    {
        FullShield = config.Bind("Shield", "FullShield", true, "满盾 100%（true）或防降落 7 盾（false）");
        AlphaAuto = config.Bind("Shield", "AlphaAuto", true, "α 覆盖角自动按星球半径计算（true）；false 用 AlphaDeg 手动值");
        AlphaDeg = config.Bind("Shield", "AlphaDeg", 38.05f, "手动 α 覆盖角（度），AlphaAuto=false 时生效");

        MinBuildSize = config.Bind("Block", "MinBuildSize", 1, "建筑禁点最小占地格数（1=全部含传送带/电线杆）");
        BlockVeins = config.Bind("Block", "BlockVeins", false, "矿脉当禁点");
        VeinInflateDeg = config.Bind("Block", "VeinInflateDeg", 3.0f, "矿脉禁点膨胀（度）");
        BlockInflateDeg = config.Bind("Block", "BlockInflateDeg", 1.5f, "禁点膨胀（度）");
        GridDeg = config.Bind("Block", "GridDeg", 1.0f, "候选网格间隔（度）");

        BlueprintReform = config.Bind("Blueprint", "BlueprintReform", false, "蓝图自带地基（全球蓝图下不兼容，自动降级）");

        HotkeyTogglePanel = config.Bind("Hotkeys", "TogglePanel",
            new KeyboardShortcut(KeyCode.F8, KeyCode.LeftControl, KeyCode.LeftShift),
            "打开/关闭设置面板（默认 Ctrl+Shift+F8；唯一默认绑定，其余功能用面板按钮或自行绑定）");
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
    }
}
