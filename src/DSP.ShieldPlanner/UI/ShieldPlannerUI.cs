using DSP.ShieldPlanner.Placement;
using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏内设置面板（Ctrl+Shift+F8 开关）+ 求解状态显示 + 屏幕横幅提示。
/// 窗口/控件全部克隆自游戏原生 UI（UXAssist 方案），字体/皮肤/中文渲染与游戏一致。
/// </summary>
public static class ShieldPlannerUI
{
    private static ShieldPlannerWindow? _win;
    private static Banner? _banner;
    private static bool _busy;
    private static float _busyStart;
    private static string _statusText = "状态：空闲（点击下方按钮开始规划或诊断）";

    public static bool IsOpen => _win != null && _win.active;

    public static bool IsBusy => _busy;

    public static float BusyStart => _busyStart;

    public static string StatusText => _statusText;

    private static bool CanInit => UIRoot.instance != null && UIRoot.instance.uiGame != null;

    /// <summary>Ctrl+Shift+F8：开关面板（首次打开时懒创建，须在游戏场景内）。</summary>
    public static void Toggle()
    {
        if (!CanInit)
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

    /// <summary>屏幕顶部横幅提示（求解中/粘贴姿态/结果摘要）。</summary>
    public static void ShowBanner(string text, float seconds = 8f)
    {
        if (!CanInit) return;
        if (_banner == null)
        {
            _banner = Banner.Create();
            if (_banner == null) return;
        }
        _banner.Show(text, seconds);
    }

    /// <summary>mod 卸载：销毁窗口与横幅，防残留 NRE。</summary>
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
    }
}

/// <summary>设置窗口本体（游戏 UI 生命周期 ManualBehaviour）。</summary>
public class ShieldPlannerWindow : ManualBehaviour
{
    private const float WinWidth = 620f;
    private const float WinHeight = 516f;
    private const float PadX = 28f;
    private const float ContentWidth = WinWidth - PadX * 2f;   // 564f
    private const float LabelWidth = 176f;
    private const float SliderX = 212f;
    private const float SliderWidth = 280f;

    private Text _statusText = null!;
    private Text _modeHint = null!;
    private UIButton _planBtn = null!, _placeBtn = null!, _blueprintBtn = null!, _diagBtn = null!;
    private MyCheckBox _fullCb = null!, _alphaAutoCb = null!, _veinsCb = null!;
    private MySlider _alphaSlider = null!, _blockInflateSlider = null!, _veinInflateSlider = null!;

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

    protected override void _OnOpen()
    {
        base._OnOpen();
        ApplyWindowRect();
        UpdateModeHint();
        UpdateAlphaDisplay();
        RefreshState();
    }

    protected override bool _OnInit()
    {
        if (!base._OnInit()) return false;
        ApplyWindowRect();
        return true;
    }

    protected override void _OnCreate()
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
        _blockInflateSlider = MySlider.CreateSlider(SliderX, 306f, root, 1.5f, 0.5f, 4f, "F1", SliderWidth, false, "°", 90f, blockLbl);
        _veinsCb = MyCheckBox.CreateCheckBox(PadX, 338f, root, "避开矿脉（不把护盾压在矿簇上）", 15);
        var veinLbl = UIUtil.AddText(PadX, 370f, root, "矿脉避让缓冲", 15, LabelWidth, 28f);
        _veinInflateSlider = MySlider.CreateSlider(SliderX, 374f, root, 1.5f, 0.5f, 5f, "F1", SliderWidth, false, "°", 90f, veinLbl);

        // —— 动作按钮（4 × 132 + 3 × 12 = 564，右端精确落 592）——
        _planBtn = UIUtil.AddButton(PadX, 414f, 132f, root, "计划", 17, () => Plugin.TryTrigger(false, false), 34f,
            "仅计算计划", "只计算推荐护盾数量与坐标并写入日志，不在星球放置任何建筑。");
        _placeBtn = UIUtil.AddButton(172f, 414f, 132f, root, "代拍", 17, () => Plugin.TryTrigger(true, false), 34f,
            "计算并代拍（推荐补洞）", "按绝对坐标将护盾加入无人机预建造队列，已有护盾会自动避让计入。");
        _blueprintBtn = UIUtil.AddButton(316f, 414f, 132f, root, "蓝图", 17, () => Plugin.TryTrigger(false, true), 34f,
            "生成全球粘贴蓝图（仅全新铺设）", "打开游戏蓝图粘贴预览：请将光标放在赤道附近并保持 0° 旋转（勿按 R）。");
        _diagBtn = UIUtil.AddButton(460f, 414f, 132f, root, "诊断", 17, () => Plugin.RunDiagnostic(), 34f,
            "实测覆盖诊断", "读取当前星球真实防御覆盖度、充能阶段，并在日志输出逐塔冗余分析。");

        // —— 底部说明（限定在 ContentWidth 内自动换行）——
        var footer = UIUtil.AddText(PadX, 458f, root,
            "补洞请用「代拍」（蓝图仅适合空星赤道 0° 旋转铺设）。Ctrl+Shift+F8 开关面板，求解中按钮禁用。",
            13, ContentWidth, 38f, TextAnchor.UpperLeft);
        footer.color = new Color(0.7f, 0.72f, 0.76f, 0.75f);

        LoadFromConfig();
        RefreshState();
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
        };
        _veinInflateSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.VeinInflateDeg.Value = _veinInflateSlider.Value;
        });

        _veinInflateSlider.SetEnable(_veinsCb.Checked);
        UpdateModeHint();
        UpdateAlphaDisplay();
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

    /// <summary>每帧（窗口打开时）：尺寸锁死 + Esc 关闭 + 状态行/按钮同步。</summary>
    protected override void _OnUpdate()
    {
        base._OnUpdate();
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
            SetButtonsEnabled(false);
            return;
        }
        var planet = GameMain.localPlanet;
        if (planet == null || planet.type == EPlanetType.Gas)
        {
            _statusText.text = planet == null
                ? "状态：当前位于太空/星系视图，操作按钮已禁用"
                : "状态：气态行星无法放置护盾，操作按钮已禁用";
            SetButtonsEnabled(false);
            return;
        }
        _statusText.text = ShieldPlannerUI.StatusText;
        SetButtonsEnabled(true);
    }

    private void SetButtonsEnabled(bool on)
    {
        SetButtonEnabled(_planBtn, on);
        SetButtonEnabled(_placeBtn, on);
        SetButtonEnabled(_blueprintBtn, on);
        SetButtonEnabled(_diagBtn, on);
    }

    private static void SetButtonEnabled(UIButton btn, bool on)
    {
        btn.enabled = on;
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

    public void Show(string text, float seconds)
    {
        _text.text = text;
        _until = Time.realtimeSinceStartup + seconds;
        gameObject.SetActive(true);
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup >= _until)
            gameObject.SetActive(false);
    }
}
