using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏原生风格滑动条（克隆自设置窗口音量条；读数独立放轨道右侧，防旋钮文字挤压发糊）。
/// </summary>
public class MySlider : MonoBehaviour
{
    public RectTransform rectTrans = null!;
    public Slider slider = null!;
    public Text valueText = null!;
    public string labelFormat = "G";
    public string suffix = "";

    private Image? _bgImage;
    private Image? _fillImage;
    private Image? _handleImage;
    private Text? _linkedLabel;
    private string? _overrideText;

    private static GameObject _baseObject = null!;

    public static void InitBaseObject()
    {
        if (_baseObject) return;
        var src = UIRoot.instance.optionWindow.audioVolumeComp;
        var go = Object.Instantiate(src.gameObject);
        go.name = "sp-slider-base";
        go.SetActive(false);
        _baseObject = go;
    }

    internal static void DestroyBaseObject()
    {
        if (_baseObject != null)
        {
            Object.Destroy(_baseObject);
            _baseObject = null!;
        }
    }

    public static MySlider CreateSlider(float x, float y, RectTransform parent, float value,
        float minValue, float maxValue, string format = "G", float width = 280f, bool wholeNumbers = false,
        string suffix = "", float valueWidth = 90f, Text? linkedLabel = null)
    {
        var go = Object.Instantiate(_baseObject);
        go.name = "sp-slider";
        go.SetActive(true);
        var sl = go.AddComponent<MySlider>();
        var rect = UIUtil.NormalizeTopLeft(sl, x, y, parent);
        sl.rectTrans = rect;
        rect.sizeDelta = new Vector2(width, 20f);

        sl.slider = go.GetComponent<Slider>();
        sl.slider.wholeNumbers = wholeNumbers;
        // 直接使用实际参数值域，不做 0-100 中间转换
        sl.slider.minValue = minValue;
        sl.slider.maxValue = maxValue;
        sl.slider.onValueChanged.RemoveAllListeners();
        sl.slider.onValueChanged.AddListener(_ => sl.UpdateLabel());
        sl.labelFormat = format;
        sl.suffix = suffix;
        sl._linkedLabel = linkedLabel;

        // 隐藏源滑块旋钮内自带的发光 Text（易发糊且空间窄），改用右侧独立读数
        var handleTxt = sl.slider.handleRect?.Find("Text");
        if (handleTxt != null)
        {
            var ht = handleTxt.GetComponent<Text>();
            if (ht != null) ht.text = "";
            handleTxt.gameObject.SetActive(false);
        }

        // 轨道右侧独立读数（与 20px 高轨道垂直居中对齐：top = -4, height = 28）
        sl.valueText = UIUtil.AddText(width + 10f, -4f, rect, "", 15, valueWidth, 28f, TextAnchor.MiddleRight);
        sl.valueText.horizontalOverflow = HorizontalWrapMode.Overflow;
        sl.valueText.color = new Color(0.92f, 0.92f, 0.92f, 0.92f);

        sl._bgImage = sl.slider.transform.Find("Background")?.GetComponent<Image>();
        if (sl._bgImage != null) sl._bgImage.color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        sl._fillImage = sl.slider.fillRect != null ? sl.slider.fillRect.GetComponent<Image>() : null;
        if (sl._fillImage != null) sl._fillImage.color = new Color(1f, 1f, 1f, 0.28f);
        sl._handleImage = sl.slider.handleRect != null ? sl.slider.handleRect.GetComponent<Image>() : null;

        sl.Value = value;
        return sl;
    }

    /// <summary>滑动值（实际值域，slider.value 直读直写）。</summary>
    public float Value
    {
        get => slider.value;
        set
        {
            var v = Mathf.Clamp(value, slider.minValue, slider.maxValue);
            slider.value = v;
            UpdateLabel();
        }
    }

    /// <summary>设置覆盖文本（如自动 α 模式下显示 "自动 38.05°"）；传 null 恢复数值读数。</summary>
    public void SetOverrideText(string? text)
    {
        _overrideText = text;
        UpdateLabel();
    }

    /// <summary>数值变化时刷新右侧读数。</summary>
    public void UpdateLabel()
    {
        if (valueText != null)
            valueText.text = _overrideText ?? (slider.value.ToString(labelFormat) + suffix);
    }

    public void SetEnable(bool on)
    {
        if (slider) slider.interactable = on;
        if (_bgImage != null)
            _bgImage.color = on ? new Color(0.5f, 0.5f, 0.5f, 0.5f) : new Color(0.35f, 0.35f, 0.35f, 0.25f);
        if (_fillImage != null)
            _fillImage.color = on ? new Color(1f, 1f, 1f, 0.28f) : new Color(0.6f, 0.6f, 0.6f, 0.12f);
        if (_handleImage != null)
            _handleImage.color = on ? Color.white : new Color(0.6f, 0.6f, 0.6f, 0.45f);
        if (valueText != null)
            valueText.color = on ? new Color(0.92f, 0.92f, 0.92f, 0.92f) : new Color(0.65f, 0.72f, 0.78f, 0.65f);
        if (_linkedLabel != null)
            _linkedLabel.color = on ? new Color(0.9f, 0.9f, 0.9f, 0.78f) : new Color(0.6f, 0.6f, 0.6f, 0.42f);
    }
}
