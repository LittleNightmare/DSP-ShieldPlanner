using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏原生风格滑动条（克隆自设置窗口音量条，借鉴 UXAssist MySlider）。
/// </summary>
public class MySlider : MonoBehaviour
{
    public RectTransform rectTrans = null!;
    public Slider slider = null!;
    public Text labelText = null!;
    public string labelFormat = "G";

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

    public static MySlider CreateSlider(float x, float y, RectTransform parent, float value,
        float minValue, float maxValue, string format = "G", float width = 0f, bool wholeNumbers = false)
    {
        var go = Object.Instantiate(_baseObject);
        go.name = "sp-slider";
        go.SetActive(true);
        var sl = go.AddComponent<MySlider>();
        var rect = UIUtil.NormalizeTopLeft(sl, x, y, parent);
        sl.rectTrans = rect;
        if (width > 0) rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);

        sl.slider = go.GetComponent<Slider>();
        sl.slider.wholeNumbers = wholeNumbers;   // 整数档位（如占地格数）吸附到整值，防拖动出小数
        // ⚠️ 学 UXAssist：slider 直接用实际值域（minValue/maxValue = 实际参数），
        // 不做 0-100 内部转换——历史教训：v0.4 的 0-100 中间层 + 映射 getter 写错
        // 导致 cfg 写入 53/56/42 百分比（候选 0 个）。转换层删掉，bug 不存在。
        sl.slider.minValue = minValue;
        sl.slider.maxValue = maxValue;
        sl.slider.onValueChanged.RemoveAllListeners();
        sl.slider.onValueChanged.AddListener(_ => sl.UpdateLabel());
        sl.labelFormat = format;
        sl.labelText = sl.slider.handleRect?.Find("Text")?.GetComponent<Text>()!;
        if (sl.labelText != null)
        {
            sl.labelText.fontSize = 16;
            if (sl.labelText.transform is RectTransform lt)
                lt.sizeDelta = new Vector2(46f, 22f);
        }
        var bg = sl.slider.transform.Find("Background")?.GetComponent<Image>();
        if (bg != null) bg.color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        var fill = sl.slider.fillRect.GetComponent<Image>();
        if (fill != null) fill.color = new Color(1f, 1f, 1f, 0.28f);

        sl.Value = value;
        return sl;
    }

    /// <summary>滑动值（实际值域，slider.value 直读直写——UXAssist 同款，无内部转换）。</summary>
    public float Value
    {
        get => slider.value;
        set
        {
            var v = Mathf.Clamp(value, slider.minValue, slider.maxValue);
            if (Mathf.Abs(v - slider.value) < 0.001f) return;
            slider.value = v;
            UpdateLabel();
        }
    }

    public void SetMinMax(float minValue, float maxValue)
    {
        slider.minValue = minValue;
        slider.maxValue = maxValue;
    }

    /// <summary>数值变化时刷新滑块文本（Slider onValueChanged 已接）。</summary>
    public void UpdateLabel()
    {
        if (labelText)
            labelText.text = slider.value.ToString(labelFormat);
    }

    public void SetEnable(bool on)
    {
        if (slider) slider.interactable = on;
    }
}
