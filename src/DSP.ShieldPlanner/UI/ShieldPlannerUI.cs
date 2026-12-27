using DSP.ShieldPlanner.Diagnostics;
using DSP.ShieldPlanner.GameData;
using DSP.ShieldPlanner.Placement;
using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>横幅提示分类（用于按场景精准清理，避免误清其它提示）。</summary>
public enum BannerTag
{
    General,
    Solving,
    PendingBlueprint,
    BlueprintPaste,
}

/// <summary>
/// 游戏内设置面板（Ctrl+Shift+F8 开关）+ 求解状态显示 + 屏幕横幅提示。
/// 窗口/控件全部克隆自游戏原生 UI（UXAssist 方案），字体/皮肤/中文渲染与游戏一致。
/// </summary>
public static class ShieldPlannerUI
{
    private const string DefaultStatusText = "状态：空闲（点击下方按钮开始规划或诊断）";

    private static ShieldPlannerWindow? _win;
    private static Banner? _banner;
    private static bool _busy;
    private static float _busyStart;
    private static string _statusText = DefaultStatusText;

    public static bool IsOpen => _win != null && _win.active;

    public static bool IsBusy => _busy;

    public static float BusyStart => _busyStart;

    public static string StatusText => _statusText;

    private static bool CanInit => UIRoot.instance != null && UIRoot.instance.uiGame != null;

    /// <summary>Ctrl+Shift+F8：开关面板（首次打开时懒创建，须在游戏场景内）。</summary>
    public static void Toggle()
    {
        if (!Plugin.IsInPlayableGame() || !CanInit)
        {
            Plugin.Log.LogWarning("[ShieldPlanner] 游戏 UI 未就绪（面板需在游戏场景内打开）");
            return;
        }
        if (_win == null)
        {
            ShieldPlannerWindow.InitBaseObject();
            MySlider.InitBaseObject();
            _win = ShieldPlannerWindow.Create();
        }
        if (IsOpen) _win.Close();
        else _win.Open();
    }

    /// <summary>若设置面板正打开，关闭之。</summary>
    public static void Close()
    {
        if (_win != null && _win.active)
            _win.Close();
    }

    /// <summary>每帧驱动窗口更新（确保 Esc 关闭、计时、尺寸锁死生效）。</summary>
    public static void Tick()
    {
        if (_win != null && _win.active)
            _win._Update();
    }

    /// <summary>求解状态切换：仅在从空闲→忙碌边沿重置计时，禁用/恢复面板动作按钮。</summary>
    public static void SetBusy(bool busy)
    {
        if (busy && !_busy)
            _busyStart = Time.realtimeSinceStartup;
        _busy = busy;
        _win?.RefreshState();
    }

    /// <summary>更新面板空闲状态摘要（显示最近一次计划/代拍/诊断结果）。</summary>
    public static void SetStatus(string text)
    {
        _statusText = text;
        _win?.RefreshState();
    }

    /// <summary>重置面板状态摘要为默认空闲文案。</summary>
    public static void ResetStatus()
    {
        _statusText = DefaultStatusText;
        _win?.RefreshState();
    }

    /// <summary>屏幕顶部横幅提示（求解中/粘贴姿态/结果摘要）。</summary>
    public static void ShowBanner(string text, float seconds = 8f, BannerTag tag = BannerTag.General)
    {
        if (!Plugin.IsInPlayableGame() || !CanInit) return;
        if (_banner == null)
        {
            _banner = Banner.Create();
            if (_banner == null) return;
        }
        _banner.Show(text, seconds, tag);
    }

    /// <summary>立即隐藏顶部横幅。</summary>
    public static void HideBanner()
    {
        _banner?.Hide();
    }

    /// <summary>仅当当前横幅匹配指定分类时隐藏（如退出粘贴模式时清粘贴引导）。</summary>
    public static void HideBannerIf(BannerTag tag)
    {
        if (_banner != null && _banner.IsShowingTag(tag))
            _banner.Hide();
    }

    /// <summary>切换或到达星球时刷新面板自动 α 与状态提示。</summary>
    public static void OnPlanetChanged()
    {
        _win?.OnPlanetChanged();
    }

    /// <summary>游戏 UIRoot 销毁时清空引用，防止残留悬空引用。</summary>
    public static void OnUIRootDestroy()
    {
        _win = null;
        _banner = null;
    }

    /// <summary>游戏对局结束/切换存档/新开局时的统一 UI 清理。</summary>
    public static void ResetSessionUI()
    {
        Close();
        HideBanner();
        ResetStatus();
        SetBusy(false);
    }

    /// <summary>mod 卸载：销毁窗口、横幅与克隆模板，防残留 NRE。</summary>
    public static void OnModDestroy()
    {
        if (_win != null)
        {
            Object.Destroy(_win.gameObject);
            _win = null;
        }
        if (_banner != null)
        {
            Object.Destroy(_banner.gameObject);
            _banner = null;
        }
        ShieldPlannerWindow.DestroyBaseObject();
        MySlider.DestroyBaseObject();
    }
}

/// <summary>设置窗口本体（游戏 UI 生命周期 ManualBehaviour）。</summary>
public class ShieldPlannerWindow : ManualBehaviour
{
    private const float WinWidth = 620f;
    private const float WinHeight = 724f;
    private const float PadX = 28f;
    private const float ContentWidth = WinWidth - PadX * 2f;   // 564f
    private const float LabelWidth = 176f;
    private const float SliderX = 212f;
    private const float SliderWidth = 280f;

    private Text _statusText = null!;
    private Text _footer = null!;
    private Text _modeHint = null!;
    private Text _darkFogHint = null!;
    private UIButton _planBtn = null!, _placeBtn = null!, _blueprintBtn = null!;
    private UIButton _diagBtn = null!, _copySummaryBtn = null!, _exportBundleBtn = null!;
    private UIButton[] _dfModeBtns = null!;
    private MyCheckBox _fullCb = null!, _alphaAutoCb = null!, _veinsCb = null!, _plantedVegeCb = null!, _debugCb = null!, _autoFoundationCb = null!;
    private MySlider _alphaSlider = null!, _blockInflateSlider = null!, _veinInflateSlider = null!, _dfMarginSlider = null!;
    private int _lastEstKB = -2;

    private static GameObject _baseObject = null!;

    /// <summary>窗口基座：克隆游戏分拣器窗口，深度清理为只剩背景/标题/关闭按钮。</summary>
    public static void InitBaseObject()
    {
        if (_baseObject) return;
        var go = Instantiate(UIRoot.instance.uiGame.inserterWindow.gameObject);
        go.SetActive(false);
        go.name = "sp-window-base";
        DestroyImmediate(go.GetComponent<UIInserterWindow>());
        DestroyImmediate(go.GetComponent<Localizer>());
        foreach (var l in go.GetComponents<UnityEngine.UI.LayoutGroup>())
            DestroyImmediate(l);
        foreach (var l in go.GetComponents<AspectRatioFitter>())
            DestroyImmediate(l);
        for (var i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i).gameObject;
            if (child.name != "panel-bg" && child.name != "shadow")
                DestroyImmediate(child);
        }
        var panelBg = go.transform.Find("panel-bg");
        if (panelBg != null)
        {
            foreach (var name in new[] { "filter-back", "take-back", "state" })
            {
                var t = panelBg.Find(name);
                if (t != null) DestroyImmediate(t.gameObject);
            }
        }
        var panelBgRt = go.transform.Find("panel-bg")?.GetComponent<RectTransform>();
        var shadow = go.transform.Find("shadow")?.GetComponent<RectTransform>();
        if (panelBgRt != null)
        {
            panelBgRt.anchorMin = Vector2.zero;
            panelBgRt.anchorMax = Vector2.one;
            panelBgRt.pivot = new Vector2(0.5f, 0.5f);
            panelBgRt.offsetMin = Vector2.zero;
            panelBgRt.offsetMax = Vector2.zero;
        }
        if (shadow != null)
        {
            shadow.anchorMin = Vector2.zero;
            shadow.anchorMax = Vector2.one;
            shadow.pivot = new Vector2(0.5f, 0.5f);
            shadow.offsetMin = Vector2.zero;
            shadow.offsetMax = Vector2.zero;
        }
        _baseObject = go;
    }

    public static ShieldPlannerWindow Create()
    {
        var go = Instantiate(_baseObject, UIRoot.instance.uiGame.transform.parent);
        go.name = "sp-config-window";
        go.SetActive(false);
        var win = go.AddComponent<ShieldPlannerWindow>();
        var btn = go.transform.Find("panel-bg")?.gameObject.GetComponentInChildren<Button>();
        if (btn != null)
        {
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(win.Close);
        }
        win.SetTitle("DSP ShieldPlanner 护盾规划");
        win._Create();
        win._Init(null);
        return win;
    }

    public void Open()
    {
        _Open();
        transform.SetAsLastSibling();
    }

    public void Close() => _Close();

    private void SetTitle(string title)
    {
        var txt = transform.Find("panel-bg/title-text")?.gameObject.GetComponent<Text>();
        if (txt != null)
        {
            var loc = txt.GetComponent<Localizer>();
            if (loc != null) DestroyImmediate(loc);
            UIUtil.ApplyTextFont(txt, txt.fontSize);
            UIUtil.StripTextFx(txt.gameObject);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.text = title;
        }
    }

    private void ApplyWindowRect()
    {
        if (transform is RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(WinWidth, WinHeight);
        }
    }

    public override void _OnOpen()
    {
        base._OnOpen();
        ApplyWindowRect();
        RefreshPlacementMode();
        UpdateModeHint();
        UpdateAlphaDisplay();
        UpdateDarkFogUI();
        RefreshState();
    }

    public override bool _OnInit()
    {
        if (!base._OnInit()) return false;
        ApplyWindowRect();
        return true;
    }

    public override void _OnCreate()
    {
        base._OnCreate();
        ApplyWindowRect();

        var root = (RectTransform)transform;

        // —— 状态区（支持 2 行换行，左 28 右 592）——
        _statusText = UIUtil.AddText(PadX, 56f, root, ShieldPlannerUI.StatusText, 15, ContentWidth, 40f, TextAnchor.UpperLeft);
        _statusText.color = new Color(1f, 0.9f, 0.65f, 0.95f);

        // —— 覆盖模式 ——
        var sec1 = UIUtil.AddText(PadX, 104f, root, "—— 覆盖模式 ——", 15, ContentWidth, 22f);
        sec1.color = new Color(0.68f, 0.85f, 1f, 0.92f);
        _fullCb = MyCheckBox.CreateCheckBox(PadX, 132f, root, "满盾模式（100% 覆盖；取消勾选 = 防降落 7 盾）", 15);
        _modeHint = UIUtil.AddText(PadX, 162f, root, "", 13, ContentWidth, 34f, TextAnchor.UpperLeft);
        _modeHint.color = new Color(0.75f, 0.78f, 0.82f, 0.82f);

        _alphaAutoCb = MyCheckBox.CreateCheckBox(PadX, 202f, root, "自动计算覆盖角 α（推荐，按星球半径适配）", 15);
        var alphaLbl = UIUtil.AddText(PadX, 234f, root, "手动覆盖角 α", 15, LabelWidth, 28f);
        _alphaSlider = MySlider.CreateSlider(SliderX, 238f, root, 38.05f, 30f, 60f, "F2", SliderWidth, false, "°", 90f, alphaLbl);

        // —— 避让设置 ——
        var sec2 = UIUtil.AddText(PadX, 274f, root, "—— 避让设置 ——", 15, ContentWidth, 22f);
        sec2.color = new Color(0.68f, 0.85f, 1f, 0.92f);
        var blockLbl = UIUtil.AddText(PadX, 302f, root, "建筑避让缓冲", 15, LabelWidth, 28f);
        _blockInflateSlider = MySlider.CreateSlider(SliderX, 306f, root, 0.5f, 0.0f, 4f, "F1", SliderWidth, false, "°", 90f, blockLbl);
        _veinsCb = MyCheckBox.CreateCheckBox(PadX, 338f, root, "避开矿脉（不把护盾压在矿簇上）", 15);
        var veinLbl = UIUtil.AddText(PadX, 370f, root, "矿脉避让缓冲", 15, LabelWidth, 28f);
        _veinInflateSlider = MySlider.CreateSlider(SliderX, 374f, root, 1.5f, 0.5f, 5f, "F1", SliderWidth, false, "°", 90f, veinLbl);

        _plantedVegeCb = MyCheckBox.CreateCheckBox(PadX, 404f, root, "避开装饰植被（保护手动种植造景，野生植被不避）", 15);

        UIUtil.AddText(PadX, 438f, root, "黑雾避让", 15, LabelWidth, 26f);
        var dfLabels = new[] { "无视", "仅地热坑", "黑雾建筑", "引怪范围" };
        var dfModes = new[]
        {
            DarkFogAvoidMode.Ignore,
            DarkFogAvoidMode.CoreOnly,
            DarkFogAvoidMode.Buildings,
            DarkFogAvoidMode.AggroRange,
        };
        var dfTips = new[]
        {
            ("无视黑雾", "求解与代拍均不避开黑雾建筑或地热坑，适合先拆光再铺或纯理论规划。"),
            ("仅避核心/地热坑", "只避开黑雾基地核心与未填埋基地坑（为地热发电站留位），外围建筑不挡路。"),
            ("避开黑雾建筑（默认）", "避开全部黑雾地面建筑与基地坑，求解与代拍均不重叠，允许贴近外围建盾。"),
            ("避开引怪/射程范围", "避开基地实时警戒圈与炮塔射程并叠加安全余量，安全不引怪。"),
        };
        _dfModeBtns = new UIButton[4];
        for (int i = 0; i < 4; i++)
        {
            var mode = dfModes[i];
            float bx = SliderX + i * 92f;   // 4 × 86 + 3 × 6 = 362（212..574）
            _dfModeBtns[i] = UIUtil.AddButton(bx, 438f, 86f, root, dfLabels[i], 13, () =>
            {
                PluginConfig.DarkFogMode.Value = mode;
                UpdateDarkFogUI();
            }, 26f, dfTips[i].Item1, dfTips[i].Item2);
        }
        _darkFogHint = UIUtil.AddText(PadX, 468f, root, "", 13, ContentWidth, 22f, TextAnchor.UpperLeft);
        _darkFogHint.color = new Color(0.75f, 0.78f, 0.82f, 0.85f);

        var dfMarginLbl = UIUtil.AddText(PadX, 494f, root, "引怪安全余量", 15, LabelWidth, 28f);
        _dfMarginSlider = MySlider.CreateSlider(SliderX, 498f, root, 8f, 0f, 40f, "F0", SliderWidth, false, "m", 90f, dfMarginLbl);

        _autoFoundationCb = MyCheckBox.CreateCheckBox(PadX, 530f, root, "代拍自动铺地基（耗背包地基与沙土，随当前样式，平面不耗）", 15);

        // —— 主动作按钮（3 × 180 + 2 × 12 = 564，右端精确落 592）——
        _planBtn = UIUtil.AddButton(PadX, 582f, 180f, root, "计划", 17, () => Plugin.TryTrigger(false, false), 34f,
            "仅计算计划", "只计算推荐护盾数量与坐标并写入日志，不在星球放置任何建筑。");
        _placeBtn = UIUtil.AddButton(220f, 582f, 180f, root, "代拍", 17, () => Plugin.TryTrigger(true, false), 34f,
            PlaceTitle, PlaceTip);
        _blueprintBtn = UIUtil.AddButton(412f, 582f, 180f, root, "蓝图", 17, () => Plugin.TryTrigger(false, true), 34f,
            "生成全球粘贴蓝图（仅全新铺设）", "打开游戏蓝图粘贴预览：请将光标放在赤道附近并保持 0° 旋转（勿按 R）。");

        // —— 辅助诊断与排障导出（独立降权行）——
        _diagBtn = UIUtil.AddButton(PadX, 626f, 80f, root, "诊断", 14, () => Plugin.RunDiagnostic(), 28f,
            "轻量实测诊断", "仅读取当前星球官方覆盖率、充能阶段与塔数摘要并显示在状态栏/日志；不修改剪贴板，不写入文件。");
        _debugCb = MyCheckBox.CreateCheckBox(120f, 627f, root, "调试记录", 14);
        _copySummaryBtn = UIUtil.AddButton(224f, 626f, 176f, root, "复制摘要 ~2KB", 13, () => Plugin.RunCopyDiagnosticSummary(), 28f,
            "复制紧凑排障摘要（会覆盖剪贴板）",
            "注意：点击后会直接覆盖系统剪贴板！生成约 1.5~3 KB 的紧凑 Markdown 报告，可直接 Ctrl+V 贴入 GitHub Issue；不写入磁盘文件。需先勾选「调试记录」。");
        _exportBundleBtn = UIUtil.AddButton(412f, 626f, 180f, root, "导出完整包 ~20KB", 13, () => Plugin.RunExportFullDiagnosticBundle(), 28f,
            "导出完整复现包 (.zip，不改剪贴板)",
            "仅写入磁盘，不修改系统剪贴板。将 report.md 与压缩禁点快照 snapshot.json.gz 打包为单个 .zip，可直接拖拽上传 Issue 或供离线复跑。需先勾选「调试记录」。");

        // —— 底部说明（限定在 ContentWidth 内自动换行）——
        _footer = UIUtil.AddText(PadX, 664f, root, SoloFooter,
            13, ContentWidth, 44f, TextAnchor.UpperLeft);
        _footer.color = new Color(0.7f, 0.72f, 0.76f, 0.75f);

        LoadFromConfig();
        RefreshState();
    }

    private const string SoloFooter = "补洞请用「代拍」（蓝图仅适合空星赤道 0° 旋转）。悬停按钮可看详细提示；勾选「调试记录」可在求解时采集轨迹并解锁摘要/完整包导出。";
    private const string PlaceTitle = "计算并代拍（推荐补洞）";
    private const string PlaceTip = "按绝对坐标将护盾加入无人机预建造队列，已有护盾会自动避让计入。开启「自动铺地基」时，水面/低地护盾会走游戏原生蓝图规则消耗背包地基与沙土自动补平（不足时弹窗确认；正处蓝图粘贴模式时跳过）。";

    private void RefreshPlacementMode()
    {
        bool online = Plugin.RequiresBlueprintPreview();
        _footer.text = online ? "联机时只预览新增护盾。蓝图跟随光标，请在赤道附近保持 0° 旋转，核对落点后确认。按 Esc 取消。" : SoloFooter;
        _autoFoundationCb.SetEnable(!online);
        _autoFoundationCb.Checked = !online && PluginConfig.AutoFoundation.Value;
        _autoFoundationCb.SetLabelText(online ? "联机时请在蓝图预览中手动确认铺地基" : "代拍自动铺地基（耗背包地基与沙土，随当前样式，平面不耗）");
        _placeBtn.GetComponentInChildren<Text>().text = online ? "联机预览" : "代拍";
        _placeBtn.tips.tipTitle = online ? "计算并预览新增护盾" : PlaceTitle;
        _placeBtn.tips.tipText = online ? "联机时通过原生蓝图建造。蓝图跟随光标，请核对位置后再确认，按 Esc 可取消。" : PlaceTip;
    }

    /// <summary>先赋值初始控件状态，再挂改动监听器，避免初始化写回冗余配置。</summary>
    private void LoadFromConfig()
    {
        _fullCb.Checked = PluginConfig.FullShield.Value;
        _alphaAutoCb.Checked = PluginConfig.AlphaAuto.Value;
        _alphaSlider.Value = PluginConfig.AlphaDeg.Value;
        _blockInflateSlider.Value = PluginConfig.BlockInflateDeg.Value;
        _veinsCb.Checked = PluginConfig.BlockVeins.Value;
        _veinInflateSlider.Value = PluginConfig.VeinInflateDeg.Value;
        _dfMarginSlider.Value = PluginConfig.DarkFogAggroMarginM.Value;
        _plantedVegeCb.Checked = PluginConfig.BlockPlantedVege.Value;
        _autoFoundationCb.Checked = PluginConfig.AutoFoundation.Value;
        _debugCb.Checked = PluginConfig.DebugRecord.Value;

        _fullCb.OnClicked += () =>
        {
            PluginConfig.FullShield.Value = _fullCb.Checked;
            UpdateModeHint();
            UpdateAlphaDisplay();
        };
        _alphaAutoCb.OnClicked += () =>
        {
            PluginConfig.AlphaAuto.Value = _alphaAutoCb.Checked;
            UpdateModeHint();
            UpdateAlphaDisplay();
        };
        _alphaSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.AlphaDeg.Value = _alphaSlider.Value;
        });
        _blockInflateSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.BlockInflateDeg.Value = _blockInflateSlider.Value;
        });
        _veinsCb.OnClicked += () =>
        {
            PluginConfig.BlockVeins.Value = _veinsCb.Checked;
            _veinInflateSlider.SetEnable(_veinsCb.Checked);
        };        _veinInflateSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.VeinInflateDeg.Value = _veinInflateSlider.Value;
        });
        _plantedVegeCb.OnClicked += () =>
        {
            PluginConfig.BlockPlantedVege.Value = _plantedVegeCb.Checked;
        };
        _autoFoundationCb.OnClicked += () =>
        {
            PluginConfig.AutoFoundation.Value = _autoFoundationCb.Checked;
        };
        _dfMarginSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.DarkFogAggroMarginM.Value = _dfMarginSlider.Value;
            UpdateDarkFogUI();
        });
        _debugCb.OnClicked += () =>
        {
            PluginConfig.DebugRecord.Value = _debugCb.Checked;
            RefreshState();
        };

        _veinInflateSlider.SetEnable(_veinsCb.Checked);
        UpdateModeHint();
        UpdateAlphaDisplay();
        UpdateDarkFogUI();
    }

    private void UpdateDarkFogUI()
    {
        if (_dfModeBtns == null || _darkFogHint == null || _dfMarginSlider == null) return;
        var mode = PluginConfig.DarkFogMode.Value;
        int activeIdx = (int)mode;
        for (int i = 0; i < _dfModeBtns.Length; i++)
        {
            var btn = _dfModeBtns[i];
            if (btn == null) continue;
            bool selected = i == activeIdx;
            btn.highlighted = selected;
            btn.RefreshTransitionsImmediately();
            var t = btn.transform.Find("button-text")?.GetComponent<Text>();
            if (t != null)
                t.color = selected ? new Color(1f, 0.88f, 0.45f, 1f) : new Color(0.72f, 0.76f, 0.82f, 0.78f);
        }

        bool isAggro = mode == DarkFogAvoidMode.AggroRange;
        _dfMarginSlider.SetEnable(isAggro);
        _dfMarginSlider.SetOverrideText(isAggro ? null : "仅引怪模式");

        _darkFogHint.text = mode switch
        {
            DarkFogAvoidMode.Ignore => "当前状态：无视黑雾（允许叠放，适合先清理黑雾后再建造）",
            DarkFogAvoidMode.CoreOnly => "当前状态：仅避基地核心与地热坑（保留地热发电站位置，外围不挡路）",
            DarkFogAvoidMode.Buildings => "当前状态：避开全部黑雾建筑与地热坑（防重叠，允许贴外围建盾）",
            DarkFogAvoidMode.AggroRange => $"当前状态：避开基地警戒与炮塔射程 + {PluginConfig.DarkFogAggroMarginM.Value:F0}m 安全余量",
            _ => "",
        };
    }

    private void UpdateAlphaDisplay()
    {
        if (_alphaSlider == null) return;
        if (_alphaAutoCb.Checked)
        {
            _alphaSlider.SetEnable(false);
            double autoAlpha = _fullCb.Checked
                ? ShieldPlannerRunner.ComputeFullAlpha(GameMain.localPlanet)
                : 52.0;
            _alphaSlider.SetOverrideText($"自动 {autoAlpha:F2}°");
        }
        else
        {
            _alphaSlider.SetEnable(true);
            _alphaSlider.SetOverrideText(null);
        }
    }

    /// <summary>满盾复选框下方的模式提示行（2 行上限，涵盖模式预期与已有盾计入）。</summary>
    private void UpdateModeHint()
    {
        if (_modeHint == null) return;
        if (!_alphaAutoCb.Checked)
            _modeHint.text = "手动 α 已接管覆盖角；上方勾选仅决定初始布局种子（20/7），已有盾覆盖会自动计入。";
        else if (_fullCb.Checked)
            _modeHint.text = "满盾模式：已有 N 个护盾时新盾约 20-N 个；已有护盾覆盖会自动计入并避开。";
        else
            _modeHint.text = "防降落模式：7 盾为数学下限，已有盾靠近两极/赤道圈才能省盾，否则按需补洞。";
    }

    /// <summary>销毁窗口克隆模板（mod 卸载时调用）。</summary>
    internal static void DestroyBaseObject()
    {
        if (_baseObject != null)
        {
            Destroy(_baseObject);
            _baseObject = null!;
        }
    }

    /// <summary>星球切换后刷新面板自动 α 显示与状态。</summary>
    public void OnPlanetChanged()
    {
        UpdateAlphaDisplay();
        RefreshState();
    }

    /// <summary>每帧（窗口打开时）：尺寸锁死 + Esc 关闭 + 状态行/按钮同步。</summary>
    public override void _OnUpdate()
    {
        base._OnUpdate();
        if (!Plugin.IsInPlayableGame())
        {
            _Close();
            return;
        }
        if (transform is RectTransform rt && rt.sizeDelta != new Vector2(WinWidth, WinHeight))
            rt.sizeDelta = new Vector2(WinWidth, WinHeight);
        if (VFInput.escape && !VFInput.inputing)
        {
            VFInput.UseEscape();
            _Close();
            return;
        }
        RefreshState();
    }

    /// <summary>状态行文本 + 动作按钮可用性（求解中或不在可建造星球时禁用）。</summary>
    public void RefreshState()
    {
        if (ShieldPlannerUI.IsBusy)
        {
            _statusText.text = $"状态：求解中… {Time.realtimeSinceStartup - ShieldPlannerUI.BusyStart:F0}s（游戏可正常操作）";
            SetPrimaryButtonsEnabled(false);
            RefreshExportButtons(false, false);
            return;
        }
        var planet = GameMain.localPlanet;
        if (planet == null || planet.type == EPlanetType.Gas)
        {
            _statusText.text = planet == null
                ? "状态：当前位于太空/星系视图，操作按钮已禁用"
                : "状态：气态行星无法放置护盾，操作按钮已禁用";
            SetPrimaryButtonsEnabled(false);
            RefreshExportButtons(false, false);
            return;
        }
        _statusText.text = ShieldPlannerUI.StatusText;
        SetPrimaryButtonsEnabled(true);
        RefreshExportButtons(true, PluginConfig.DebugRecord.Value);
    }

    private void RefreshExportButtons(bool planetValid, bool debugEnabled)
    {
        int estKB = planetValid ? DiagnosticReportBuilder.EstimateFullBundleKB(GameMain.localPlanet) : 0;
        if (estKB != _lastEstKB)
        {
            _lastEstKB = estKB;
            var txt = _exportBundleBtn.transform.Find("button-text")?.GetComponent<Text>();
            if (txt != null)
                txt.text = estKB > 0 ? $"导出完整包 ~{estKB}KB" : "导出完整包";
            _exportBundleBtn.tips.tipText =
                $"仅写入磁盘，不修改系统剪贴板。将 report.md 与压缩禁点快照 snapshot.json.gz 打包为单个 .zip{(estKB > 0 ? $"（当前星球预估约 {estKB} KB）" : "")}，可直接拖拽上传 Issue 或供离线复跑。需先勾选「调试记录」。";
            _exportBundleBtn.UpdateTip();
        }
        bool exportOn = planetValid && debugEnabled;
        SetButtonEnabled(_copySummaryBtn, exportOn);
        SetButtonEnabled(_exportBundleBtn, exportOn);
    }

    private void SetPrimaryButtonsEnabled(bool on)
    {
        SetButtonEnabled(_planBtn, on);
        SetButtonEnabled(_placeBtn, on);
        SetButtonEnabled(_blueprintBtn, on);
        SetButtonEnabled(_diagBtn, on);
    }

    private static void SetButtonEnabled(UIButton btn, bool on)
    {
        btn.enabled = true; // 保持 UIButton.Update 运行以显示悬停提示，点击由 button.interactable 拦截
        btn.button.interactable = on;
        var t = btn.transform.Find("button-text")?.GetComponent<Text>();
        if (t != null) t.color = on ? new Color(1f, 1f, 1f, 0.9f) : new Color(0.6f, 0.6f, 0.6f, 0.45f);
    }
}

/// <summary>屏幕顶部横幅（独立于面板，倒计时自动隐藏）。</summary>
public class Banner : MonoBehaviour
{
    private Text _text = null!;
    private float _until;
    private BannerTag _tag;

    public bool IsShowingTag(BannerTag tag) => gameObject.activeSelf && _tag == tag;

    public static Banner Create()
    {
        var src = UIRoot.instance.uiGame.assemblerWindow.stateText;
        var txt = Instantiate(src);
        txt.gameObject.name = "sp-banner";
        var loc = txt.GetComponent<Localizer>();
        if (loc != null) DestroyImmediate(loc);
        UIUtil.StripTextFx(txt.gameObject);   // 源文本自带辉光，发糊看不清
        UIUtil.ApplyTextFont(txt, 24);
        txt.text = "";
        txt.fontSize = 24;
        txt.color = new Color(1f, 0.85f, 0.5f, 1f);
        txt.alignment = TextAnchor.UpperCenter;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        var rt = txt.rectTransform;
        rt.SetParent(UIRoot.instance.uiGame.transform.parent, false);
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -70f);
        rt.sizeDelta = new Vector2(1200f, 80f);
        var banner = txt.gameObject.AddComponent<Banner>();
        banner._text = txt;
        txt.gameObject.SetActive(false);
        return banner;
    }

    public void Show(string text, float seconds, BannerTag tag)
    {
        _tag = tag;
        _text.text = text;
        _until = Time.realtimeSinceStartup + seconds;
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        _tag = BannerTag.General;
        if (_text != null) _text.text = "";
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!Plugin.IsInPlayableGame() || Time.realtimeSinceStartup >= _until)
            Hide();
    }
}
