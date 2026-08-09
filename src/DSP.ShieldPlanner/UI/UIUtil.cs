using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏原生 UGUI 克隆工具：所有控件均克隆自 UIRoot 下游戏自带 UI
/// （字体/皮肤/中文渲染全部与游戏一致，零外部资源依赖）。
/// 方案借鉴 UXAssist（其借鉴自 LSTM：hetima/DSP_LSTM MyWindowCtl）。
/// </summary>
public static class UIUtil
{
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

    /// <summary>文本（克隆自制造台窗口状态文本，游戏原生字体）。</summary>
    public static Text AddText(float x, float y, RectTransform parent, string label, int fontSize = 14)
    {
        var src = UIRoot.instance.uiGame.assemblerWindow.stateText;
        var txt = Object.Instantiate(src);
        txt.gameObject.name = "sp-label";
        txt.text = label;
        txt.color = new Color(1f, 1f, 1f, 0.6f);
        txt.alignment = TextAnchor.MiddleLeft;
        txt.fontSize = fontSize;
        txt.rectTransform.sizeDelta = new Vector2(txt.preferredWidth + 8f, txt.preferredHeight + 8f);
        NormalizeTopLeft(txt, x, y, parent);
        return txt;
    }

    /// <summary>按钮（克隆自统计面板 CPU 按钮）。</summary>
    public static UIButton AddButton(float x, float y, float width, RectTransform parent, string text,
        int fontSize = 16, UnityAction? onClick = null)
    {
        var panel = UIRoot.instance.uiGame.statWindow.performancePanelUI;
        var btn = Object.Instantiate(panel.cpuActiveButton);
        btn.gameObject.name = "sp-button";
        var rect = NormalizeTopLeft(btn, x, y, parent);
        rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
        var l = btn.transform.Find("button-text")?.GetComponent<Localizer>();
        var t = btn.transform.Find("button-text")?.GetComponent<Text>();
        if (l != null)
        {
            l.stringKey = text;
            l.translation = text;
        }
        if (t != null)
        {
            t.text = text;
            t.fontSize = fontSize;
        }
        btn.tips = new UIButton.TipSettings();
        btn.button.onClick.RemoveAllListeners();
        if (onClick != null) btn.button.onClick.AddListener(onClick);
        return btn;
    }
}
