using UnityEngine;
using UnityEngine.UI;

namespace DSP.ShieldPlanner.UI;

/// <summary>
/// 游戏原生风格复选框（克隆自建造菜单 uxFacilityCheck，借鉴 UXAssist MyCheckBox）。
/// </summary>
public class MyCheckBox : MonoBehaviour
{
    public RectTransform rectTrans = null!;
    public UIButton uiButton = null!;
    public Image checkImage = null!;
    public Text labelText = null!;
    private bool _checked;

    private static GameObject _baseObject = null!;

    private static readonly Color BoxColor = new(1f, 1f, 1f, 100f / 255f);
    private static readonly Color CheckColor = new(1f, 1f, 1f, 1f);
    private static readonly Color TextColor = new(178f / 255f, 178f / 255f, 178f / 255f, 168f / 255f);

    public static void InitBaseObject()
    {
        if (_baseObject) return;
        var go = Object.Instantiate(UIRoot.instance.uiGame.buildMenu.uxFacilityCheck.gameObject);
        go.name = "sp-checkbox-base";
        go.SetActive(false);
        var comp = go.transform.Find("text");
        if (comp)
        {
            var txt = comp.GetComponent<Text>();
            if (txt) txt.text = "";
            var localizer = comp.GetComponent<Localizer>();
            if (localizer) Object.DestroyImmediate(localizer);
        }
        _baseObject = go;
    }

    public static MyCheckBox CreateCheckBox(float x, float y, RectTransform parent, string label = "", int fontSize = 15)
    {
        var go = Object.Instantiate(_baseObject);
        go.name = "sp-checkbox";
        go.SetActive(true);
        var cb = go.AddComponent<MyCheckBox>();
        var rect = UIUtil.NormalizeTopLeft(cb, x, y, parent);
        cb.rectTrans = rect;
        cb.uiButton = go.GetComponent<UIButton>();
        cb.checkImage = go.transform.Find("checked")?.GetComponent<Image>()!;
        UIUtil.NormalizeTopLeft(cb.checkImage, 0f, 0f);
        var child = go.transform.Find("text");
        if (child)
        {
            cb.labelText = child.GetComponent<Text>()!;
            if (cb.labelText)
            {
                cb.labelText.text = "";
                cb.labelText.fontSize = fontSize;
                cb.UpdateLabelTextWidth();
            }
        }
        cb.uiButton.onClick += _ => cb.Checked = !cb.Checked;
        cb.SetLabelText(label);
        return cb;
    }

    private void UpdateLabelTextWidth()
    {
        if (labelText)
            labelText.rectTransform.sizeDelta = new Vector2(labelText.preferredWidth, labelText.rectTransform.sizeDelta.y);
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
        if (labelText != null)
        {
            labelText.text = val;
            UpdateLabelTextWidth();
        }
    }

    /// <summary>禁用/启用（灰色 + 不可点）。</summary>
    public void SetEnable(bool on)
    {
        if (uiButton) uiButton.enabled = on;
        if (on)
        {
            if (checkImage) checkImage.color = CheckColor;
            if (labelText) labelText.color = TextColor;
        }
        else
        {
            if (checkImage) checkImage.color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            if (labelText) labelText.color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        }
    }
}
