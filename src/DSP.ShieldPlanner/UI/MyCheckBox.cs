using System;
using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>纯代码自建复选框。
/// ⚠️ 历史教训：克隆 uxFacilityCheck（建造菜单设施筛选器开关）会带出"设置筛选器"标签/齿轮/tips 残留——
/// 三轮清理未净，2026-08-09 定案改为纯代码构建，视觉与功能等效。</summary>
public class MyCheckBox : MonoBehaviour
{
    private const float BoxSize = 20f;
    private const float CheckInset = 4f;
    private const float LabelGap = 8f;
    private const float RowHeight = 26f;

    public RectTransform rectTrans = null!;
    public Image checkImage = null!;
    public Text labelText = null!;
    public event Action? OnClicked;

    private Button _button = null!;
    private Image _boxImage = null!;
    private bool _checked;

    private static readonly Color BoxColor = new(1f, 1f, 1f, 100f / 255f);
    private static readonly Color CheckColor = new(1f, 1f, 1f, 1f);
    private static readonly Color TextColor = new(215f / 255f, 215f / 255f, 215f / 255f, 225f / 255f);
    private static readonly Color DimColor = new(0.5f, 0.5f, 0.5f, 0.5f);

    public static MyCheckBox CreateCheckBox(float x, float y, RectTransform parent, string label = "", int fontSize = 15)
    {
        var go = new GameObject("sp-checkbox", typeof(RectTransform), typeof(Image), typeof(Button));
        var cb = go.AddComponent<MyCheckBox>();
        cb.rectTrans = UIUtil.NormalizeTopLeft(cb, x, y, parent);

        var hitImage = go.GetComponent<Image>();
        hitImage.color = Color.clear;

        cb._button = go.GetComponent<Button>();
        cb._button.transition = Selectable.Transition.None;

        // 方框（与 26px 行高垂直居中对齐：top = 3）
        var boxGo = new GameObject("box", typeof(RectTransform), typeof(Image));
        cb._boxImage = boxGo.GetComponent<Image>();
        cb._boxImage.color = BoxColor;
        cb._boxImage.raycastTarget = false;
        var boxRect = UIUtil.NormalizeTopLeft(cb._boxImage, 0f, (RowHeight - BoxSize) * 0.5f, cb.rectTrans);
        boxRect.sizeDelta = new Vector2(BoxSize, BoxSize);

        // 勾选图
        var checkGo = new GameObject("checked", typeof(RectTransform), typeof(Image));
        cb.checkImage = checkGo.GetComponent<Image>();
        cb.checkImage.color = CheckColor;
        cb.checkImage.raycastTarget = false;
        var checkRect = UIUtil.NormalizeTopLeft(cb.checkImage, CheckInset, CheckInset, boxRect);
        checkRect.sizeDelta = new Vector2(BoxSize - CheckInset * 2f, BoxSize - CheckInset * 2f);

        // 标签（固定 26px 行高 MiddleLeft，与方框像素级对齐）
        cb.labelText = UIUtil.AddText(BoxSize + LabelGap, 0f, cb.rectTrans, "", fontSize, 0f, RowHeight, TextAnchor.MiddleLeft);
        cb.labelText.color = TextColor;
        cb.labelText.raycastTarget = false;

        cb._button.onClick.AddListener(() =>
        {
            cb.Checked = !cb.Checked;
            cb.OnClicked?.Invoke();
        });

        cb.Checked = false;
        cb.SetLabelText(label);
        return cb;
    }

    private void UpdateLabelTextWidth()
    {
        var labelWidth = labelText.preferredWidth + 4f;
        labelText.rectTransform.sizeDelta = new Vector2(labelWidth, RowHeight);
        rectTrans.sizeDelta = new Vector2(BoxSize + LabelGap + labelWidth, RowHeight);
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            _checked = value;
            checkImage.enabled = value;
        }
    }

    public void SetLabelText(string val)
    {
        labelText.text = val;
        UpdateLabelTextWidth();
    }

    /// <summary>禁用/启用（灰色 + 不可点）。</summary>
    public void SetEnable(bool on)
    {
        _button.interactable = on;
        _boxImage.color = on ? BoxColor : DimColor;
        checkImage.color = on ? CheckColor : DimColor;
        labelText.color = on ? TextColor : DimColor;
    }
}
