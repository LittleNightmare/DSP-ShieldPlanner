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

    public static bool IsOpen => _win != null && _win.active;

    public static bool IsBusy => _busy;

    public static float BusyStart => _busyStart;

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

    /// <summary>求解状态切换：禁用/恢复面板动作按钮 + 状态行。</summary>
    public static void SetBusy(bool busy)
    {
        _busy = busy;
        _busyStart = Time.realtimeSinceStartup;
        _win?.RefreshState();
    }

    /// <summary>屏幕顶部横幅提示（求解中/粘贴姿态等关键信息）。</summary>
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
    private const float WinWidth = 640f;
    private const float WinHeight = 620f;

    private Text _statusText = null!;
    private UIButton _planBtn = null!, _placeBtn = null!, _blueprintBtn = null!, _diagBtn = null!;
    private MyCheckBox _fullCb = null!, _alphaAutoCb = null!, _veinsCb = null!, _reformCb = null!;
    private MySlider _alphaSlider = null!, _minSizeSlider = null!, _veinInflateSlider = null!, _blockInflateSlider = null!, _gridSlider = null!;

    private static GameObject _baseObject = null!;

    /// <summary>窗口基座：克隆游戏分拣器窗口，深度清理为只剩背景/标题/关闭按钮。
    /// ⚠️ 历史教训：Destroy 延迟到帧末 → 克隆体上 UIInserterWindow 复活（每帧恢复源尺寸 290 + 状态区刷新）；
    /// panel-bg 内部的分拣器功能子物体（filter-back"设置筛选器"/take-back/state）是残留文本来源——必须清。</summary>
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
        // panel-bg 内部功能子物体清理（"设置筛选器"真身在 filter-back/filter-name）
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
            // 清空再绑定：克隆自源窗口的 onClick 可能还引用已销毁的 UIInserterWindow（点击静默无反应）
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(win.Close);
        }
        win.SetTitle("DSP ShieldPlanner 设置");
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
            UIUtil.ApplyTextFont(txt, txt.fontSize);
            UIUtil.StripTextFx(txt.gameObject);
            txt.text = title;
        }
    }

    /// <summary>打开时强制校正实际尺寸（克隆源窗口 290 宽曾被外部覆盖，此处锁死 640）。</summary>
    protected override void _OnOpen()
    {
        base._OnOpen();
        if (transform is RectTransform rt)
        {
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(WinWidth, WinHeight);
        }
    }

    protected override bool _OnInit()
    {
        if (!base._OnInit()) return false;
        if (transform is RectTransform rt)
            rt.anchoredPosition = new Vector2(0f, 0f);   // 屏幕居中
        return true;
    }

    protected override void _OnCreate()
    {
        base._OnCreate();
        if (transform is RectTransform rt)
            rt.sizeDelta = new Vector2(WinWidth, WinHeight);

        var root = (RectTransform)transform;

        // —— 状态行 ——
        _statusText = UIUtil.AddText(30f, 64f, root, "状态：空闲", 18);

        // —— 求解设置 ——
        UIUtil.AddText(30f, 100f, root, "—— 求解设置 ——", 16);
        _fullCb = MyCheckBox.CreateCheckBox(30f, 128f, root, "满盾模式（100% 覆盖；不勾=防降落 7 盾）");
        _alphaAutoCb = MyCheckBox.CreateCheckBox(30f, 158f, root, "α 自动（按星球半径计算）");
        UIUtil.AddText(30f, 196f, root, "手动 α（°）", 16);
        _alphaSlider = MySlider.CreateSlider(240f, 192f, root, 38.05f, 30f, 60f, "F1", 240f);
        UIUtil.AddText(30f, 232f, root, "建筑禁点最小占地（格）", 16);
        _minSizeSlider = MySlider.CreateSlider(240f, 228f, root, 1f, 1f, 3f, "F0", 240f, true);
        _veinsCb = MyCheckBox.CreateCheckBox(30f, 262f, root, "矿脉当禁点");
        UIUtil.AddText(30f, 298f, root, "矿脉膨胀（°）", 16);
        _veinInflateSlider = MySlider.CreateSlider(240f, 294f, root, 3f, 0f, 6f, "F1", 240f);
        UIUtil.AddText(30f, 334f, root, "禁点膨胀（°）", 16);
        _blockInflateSlider = MySlider.CreateSlider(240f, 330f, root, 1.5f, 0f, 4f, "F1", 240f);
        UIUtil.AddText(30f, 370f, root, "候选网格间隔（°）", 16);
        _gridSlider = MySlider.CreateSlider(240f, 366f, root, 1f, 0.5f, 2f, "F2", 240f);

        // —— 蓝图与放置 ——
        UIUtil.AddText(30f, 412f, root, "—— 蓝图与放置 ——", 16);
        _reformCb = MyCheckBox.CreateCheckBox(30f, 440f, root, "蓝图自带地基（全球蓝图机制不兼容，自动降级）");

        // —— 动作按钮（求解中禁用）——
        _planBtn = UIUtil.AddButton(30f, 504f, 140f, root, "计划", 18, () => Plugin.TryTrigger(false, false));
        _placeBtn = UIUtil.AddButton(180f, 504f, 140f, root, "代拍", 18, () => Plugin.TryTrigger(true, false));
        _blueprintBtn = UIUtil.AddButton(330f, 504f, 140f, root, "蓝图", 18, () => Plugin.TryTrigger(false, true));
        _diagBtn = UIUtil.AddButton(480f, 504f, 140f, root, "诊断", 18, () => Plugin.RunDiagnostic());

        // —— 底部热键提示 ——
        UIUtil.AddText(30f, 560f, root,
            "F8 面板（默认）· 计划/代拍/蓝图/诊断用面板按钮 · F9~F12 默认不绑定（cfg 可绑）| 求解中禁用", 14);

        LoadFromConfig();
        RefreshState();
    }

    /// <summary>从配置读入控件初始值；控件改动即时写回配置（内存，定时落盘）。</summary>
    private void LoadFromConfig()
    {
        _fullCb.Checked = PluginConfig.FullShield.Value;
        _fullCb.OnClicked += () => PluginConfig.FullShield.Value = _fullCb.Checked;
        _alphaAutoCb.Checked = PluginConfig.AlphaAuto.Value;
        _alphaAutoCb.OnClicked += () =>
        {
            PluginConfig.AlphaAuto.Value = _alphaAutoCb.Checked;
            _alphaSlider.SetEnable(!_alphaAutoCb.Checked);
        };
        _alphaSlider.Value = PluginConfig.AlphaDeg.Value;
        _alphaSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.AlphaDeg.Value = _alphaSlider.Value;
        });
        _minSizeSlider.Value = PluginConfig.MinBuildSize.Value;
        _minSizeSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.MinBuildSize.Value = Mathf.RoundToInt(_minSizeSlider.Value);
        });
        _veinsCb.Checked = PluginConfig.BlockVeins.Value;
        _veinsCb.OnClicked += () =>
        {
            PluginConfig.BlockVeins.Value = _veinsCb.Checked;
            _veinInflateSlider.SetEnable(_veinsCb.Checked);
        };
        _veinInflateSlider.Value = PluginConfig.VeinInflateDeg.Value;
        _veinInflateSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.VeinInflateDeg.Value = _veinInflateSlider.Value;
        });
        _blockInflateSlider.Value = PluginConfig.BlockInflateDeg.Value;
        _blockInflateSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.BlockInflateDeg.Value = _blockInflateSlider.Value;
        });
        _gridSlider.Value = PluginConfig.GridDeg.Value;
        _gridSlider.slider.onValueChanged.AddListener(_ =>
        {
            PluginConfig.GridDeg.Value = _gridSlider.Value;
        });
        _reformCb.Checked = PluginConfig.BlueprintReform.Value;
        _reformCb.OnClicked += () => PluginConfig.BlueprintReform.Value = _reformCb.Checked;

        _alphaSlider.SetEnable(!_alphaAutoCb.Checked);
        _veinInflateSlider.SetEnable(_veinsCb.Checked);
    }

    /// <summary>每帧（窗口打开时）：尺寸锁死 + Esc 关闭 + 状态行/按钮同步。</summary>
    protected override void _OnUpdate()
    {
        base._OnUpdate();
        // 尺寸锁死（克隆源窗口 290 宽曾被外部覆盖回）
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

    /// <summary>状态行文本 + 动作按钮可用性（求解中禁用）。</summary>
    public void RefreshState()
    {
        if (ShieldPlannerUI.IsBusy)
        {
            _statusText.text = $"求解中… {Time.realtimeSinceStartup - ShieldPlannerUI.BusyStart:F0}s（游戏可正常操作）";
            SetButtonEnabled(_planBtn, false);
            SetButtonEnabled(_placeBtn, false);
            SetButtonEnabled(_blueprintBtn, false);
            SetButtonEnabled(_diagBtn, false);
        }
        else
        {
            _statusText.text = "状态：空闲";
            SetButtonEnabled(_planBtn, true);
            SetButtonEnabled(_placeBtn, true);
            SetButtonEnabled(_blueprintBtn, true);
            SetButtonEnabled(_diagBtn, true);
        }
    }

    private static void SetButtonEnabled(UIButton btn, bool on)
    {
        // 双保险：UIButton 只管游戏内高亮/提示，点击由底层 Unity Button 分发——
        // 必须 interactable=false 才能真正阻断（enabled=false 只是"假装禁用"）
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
        UIUtil.StripTextFx(txt.gameObject);   // 源文本自带辉光，发糊看不清
        UIUtil.ApplyTextFont(txt, 26);
        txt.text = "";
        txt.fontSize = 26;
        txt.color = new Color(1f, 0.85f, 0.5f, 1f);
        txt.alignment = TextAnchor.UpperCenter;
        var rt = txt.rectTransform;
        rt.SetParent(UIRoot.instance.uiGame.transform.parent, false);
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -70f);
        rt.sizeDelta = new Vector2(1200f, 60f);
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
