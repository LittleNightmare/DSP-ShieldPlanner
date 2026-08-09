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
            MyCheckBox.InitBaseObject();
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
    private const float WinWidth = 520f;
    private const float WinHeight = 588f;

    private Text _statusText = null!;
    private UIButton _planBtn = null!, _placeBtn = null!, _blueprintBtn = null!;
    private MyCheckBox _fullCb = null!, _alphaAutoCb = null!, _veinsCb = null!, _reformCb = null!, _verifyCb = null!;
    private MySlider _alphaSlider = null!, _minSizeSlider = null!, _veinInflateSlider = null!, _blockInflateSlider = null!, _gridSlider = null!;

    private static GameObject _baseObject = null!;

    /// <summary>窗口基座：克隆游戏分拣器窗口，只留 panel-bg（背景）+ shadow（阴影）。</summary>
    public static void InitBaseObject()
    {
        if (_baseObject) return;
        var go = Instantiate(UIRoot.instance.uiGame.inserterWindow.gameObject);
        go.SetActive(false);
        go.name = "sp-window-base";
        Destroy(go.GetComponent<UIInserterWindow>());
        for (var i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i).gameObject;
            if (child.name != "panel-bg" && child.name != "shadow")
                Destroy(child);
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
        if (btn != null) btn.onClick.AddListener(win.Close);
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
        if (txt != null) txt.text = title;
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
        _statusText = UIUtil.AddText(30f, 62f, root, "状态：空闲", 16);

        // —— 求解设置 ——
        UIUtil.AddText(30f, 94f, root, "—— 求解设置 ——", 14);
        _fullCb = MyCheckBox.CreateCheckBox(30f, 118f, root, "满盾模式（100% 覆盖；不勾=防降落 7 盾）");
        _alphaAutoCb = MyCheckBox.CreateCheckBox(30f, 148f, root, "α 自动（按星球半径计算）");
        UIUtil.AddText(30f, 186f, root, "手动 α（°）", 14);
        _alphaSlider = MySlider.CreateSlider(180f, 182f, root, 38.05f, 30f, 60f, "F1", 240f);
        UIUtil.AddText(30f, 222f, root, "建筑禁点最小占地（格）", 14);
        _minSizeSlider = MySlider.CreateSlider(180f, 218f, root, 1f, 1f, 3f, "F0", 240f);
        _veinsCb = MyCheckBox.CreateCheckBox(30f, 252f, root, "矿脉当禁点");
        UIUtil.AddText(30f, 284f, root, "矿脉膨胀（°）", 14);
        _veinInflateSlider = MySlider.CreateSlider(180f, 280f, root, 3f, 0f, 6f, "F1", 240f);
        UIUtil.AddText(30f, 320f, root, "禁点膨胀（°）", 14);
        _blockInflateSlider = MySlider.CreateSlider(180f, 316f, root, 1.5f, 0f, 4f, "F1", 240f);
        UIUtil.AddText(30f, 356f, root, "候选网格间隔（°）", 14);
        _gridSlider = MySlider.CreateSlider(180f, 352f, root, 1f, 0.5f, 2f, "F2", 240f);

        // —— 蓝图与放置 ——
        UIUtil.AddText(30f, 396f, root, "—— 蓝图与放置 ——", 14);
        _reformCb = MyCheckBox.CreateCheckBox(30f, 420f, root, "蓝图自带地基（全球蓝图机制不兼容，自动降级）");
        _verifyCb = MyCheckBox.CreateCheckBox(30f, 450f, root, "F10 代拍后自动验证覆盖%");

        // —— 动作按钮（求解中禁用）——
        _planBtn = UIUtil.AddButton(30f, 482f, 140f, root, "计划 (F9)", 16, () => Plugin.TryTrigger(false, false));
        _placeBtn = UIUtil.AddButton(176f, 482f, 140f, root, "代拍 (F10)", 16, () => Plugin.TryTrigger(true, false));
        _blueprintBtn = UIUtil.AddButton(322f, 482f, 140f, root, "蓝图 (F11)", 16, () => Plugin.TryTrigger(false, true));

        // —— 底部热键提示 ——
        UIUtil.AddText(30f, 532f, root,
            "热键：Ctrl+Shift+F8 面板 · F9 计划 / F10 代拍 / F11 蓝图 / F12 诊断 | 求解中按钮禁用", 12);

        LoadFromConfig();
        RefreshState();
    }

    /// <summary>从配置读入控件初始值；控件改动即时写回配置（内存，定时落盘）。</summary>
    private void LoadFromConfig()
    {
        _fullCb.Checked = PluginConfig.FullShield.Value;
        _fullCb.uiButton.onClick += _ => PluginConfig.FullShield.Value = _fullCb.Checked;
        _alphaAutoCb.Checked = PluginConfig.AlphaAuto.Value;
        _alphaAutoCb.uiButton.onClick += _ =>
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
        _veinsCb.uiButton.onClick += _ =>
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
        _reformCb.uiButton.onClick += _ => PluginConfig.BlueprintReform.Value = _reformCb.Checked;
        _verifyCb.Checked = PluginConfig.AutoVerify.Value;
        _verifyCb.uiButton.onClick += _ => PluginConfig.AutoVerify.Value = _verifyCb.Checked;

        _alphaSlider.SetEnable(!_alphaAutoCb.Checked);
        _veinInflateSlider.SetEnable(_veinsCb.Checked);
    }

    /// <summary>每帧（窗口打开时）：Esc 关闭 + 状态行/按钮同步。</summary>
    protected override void _OnUpdate()
    {
        base._OnUpdate();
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
        }
        else
        {
            _statusText.text = "状态：空闲";
            SetButtonEnabled(_planBtn, true);
            SetButtonEnabled(_placeBtn, true);
            SetButtonEnabled(_blueprintBtn, true);
        }
    }

    private static void SetButtonEnabled(UIButton btn, bool on)
    {
        btn.enabled = on;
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
