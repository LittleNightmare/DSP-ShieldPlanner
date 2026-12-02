using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏原生 UGUI 克隆工具：控件克隆自游戏自带 UI（字体/皮肤/中文渲染与游戏一致）。
/// ⚠️ 2026-08-09 定案：克隆文字一律换微软雅黑动态字体（克隆源自带发光材质，清组件无效，
/// 文字过曝发糊——用户实测三轮后改字体根治）；辉光残留组件（Shadow/Outline/PositionAsUV1）一并清除。
/// </summary>
public static class UIUtil
{
    private static readonly Dictionary<int, Font> FontCache = new();

    /// <summary>微软雅黑动态字体（按字号缓存，Windows 系统字体，无辉光材质）。</summary>
    internal static void ApplyTextFont(Text text, int fontSize)
    {
        if (!FontCache.TryGetValue(fontSize, out var font))
        {
            font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", fontSize);
            FontCache.Add(fontSize, font);
        }
        text.font = font;
        text.material = font.material;
    }

    /// <summary>清除 GameObject 上所有 UGUI 文字特效（克隆的游戏控件自带辉光）。</summary>
    internal static void StripTextFx(GameObject go)
    {
        if (go == null) return;
        foreach (var fx in go.GetComponents<Shadow>())
            Object.DestroyImmediate(fx);
        foreach (var fx in go.GetComponents<Outline>())
            Object.DestroyImmediate(fx);
        foreach (var fx in go.GetComponents<PositionAsUV1>())
            Object.DestroyImmediate(fx);
    }

    /// <summary>左上角锚定布局（游戏 UI 常用坐标系：x 向右、y 向下）。</summary>
    public static RectTransform NormalizeTopLeft(Component cmp, float left, float top, Transform? parent = null)
    {
        if (cmp.transform is not RectTransform rect) return null!;
        if (parent != null) rect.SetParent(parent, false);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition3D = new Vector3(left, -top, 0f);
        return rect;
    }

    /// <summary>文本（克隆自制造台窗口状态文本 + 清除 Localizer/辉光并换微软雅黑）。
    /// maxWidth &gt; 0 时自动换行并限定宽度；否则单行溢出。</summary>
    public static Text AddText(float x, float y, RectTransform parent, string label, int fontSize = 14,
        float maxWidth = 0f, float height = 0f, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var src = UIRoot.instance.uiGame.assemblerWindow.stateText;
        var txt = Object.Instantiate(src);
        txt.gameObject.name = "sp-label";
        var loc = txt.GetComponent<Localizer>();
        if (loc != null) Object.DestroyImmediate(loc);
        StripTextFx(txt.gameObject);          // 源文本自带辉光，放大后发糊
        ApplyTextFont(txt, fontSize);         // 换系统字体（材质级辉光根治）
        txt.text = label;
        txt.color = new Color(0.9f, 0.9f, 0.9f, 0.78f);
        txt.alignment = alignment;
        txt.fontSize = fontSize;
        if (maxWidth > 0f)
        {
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.rectTransform.sizeDelta = new Vector2(maxWidth, height > 0f ? height : txt.preferredHeight + 6f);
        }
        else
        {
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.rectTransform.sizeDelta = new Vector2(txt.preferredWidth + 8f, height > 0f ? height : txt.preferredHeight + 4f);
        }
        NormalizeTopLeft(txt, x, y, parent);
        return txt;
    }

    /// <summary>按钮（克隆自统计面板 CPU 按钮；清除 Localizer 并换微软雅黑清辉光）。</summary>
    public static UIButton AddButton(float x, float y, float width, RectTransform parent, string text,
        int fontSize = 16, UnityAction? onClick = null, float height = 34f,
        string? tipTitle = null, string? tipText = null)
    {
        var panel = UIRoot.instance.uiGame.statWindow.performancePanelUI;
        var btn = Object.Instantiate(panel.cpuActiveButton);
        btn.gameObject.name = "sp-button";
        var rect = NormalizeTopLeft(btn, x, y, parent);
        rect.sizeDelta = new Vector2(width, height);
        var btnTextObj = btn.transform.Find("button-text");
        var l = btnTextObj?.GetComponent<Localizer>();
        if (l != null) Object.DestroyImmediate(l);
        var t = btnTextObj?.GetComponent<Text>();
        if (t != null)
        {
            StripTextFx(t.gameObject);        // 按钮文字自带阴影/描边，放大后发糊
            ApplyTextFont(t, fontSize);
            t.text = text;
            t.fontSize = fontSize;
            t.color = new Color(1f, 1f, 1f, 0.9f);
            t.fontStyle = FontStyle.Normal;
            t.alignment = TextAnchor.MiddleCenter;
        }
        btn.tips = new UIButton.TipSettings();
        if (!string.IsNullOrEmpty(tipTitle) || !string.IsNullOrEmpty(tipText))
        {
            btn.tips.topLevel = true;
            btn.tips.corner = 2;
            btn.tips.width = 280;
            btn.tips.delay = 0.2f;
            btn.tips.offset = new Vector2(0f, 10f);
            btn.tips.tipTitle = tipTitle ?? text;
            btn.tips.tipText = tipText ?? "";
            btn.UpdateTip();
        }
        btn.button.onClick.RemoveAllListeners();
        if (onClick != null) btn.button.onClick.AddListener(onClick);
        return btn;
    }
}
