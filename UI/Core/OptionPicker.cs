using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>左右箭頭選項列：目前值置中，左右切換。不可操作時箭頭隱藏，僅顯示目前值。</summary>
public class OptionPicker : MonoBehaviour
{
    public Action<int> OnStep;

    private PixelButton _prev;
    private PixelButton _next;
    private Text _text;
    private int _width;

    public static OptionPicker Create(Transform parent, string name, int width, bool dark)
    {
        Image bg = UiKit.Panel(parent, dark ? "input_normal" : "paper_inset", name, false);
        OptionPicker p = bg.gameObject.AddComponent<OptionPicker>();
        p._width = width;
        p._text = UiKit.Label(bg.transform, string.Empty, dark ? UiTheme.PaperBright : UiTheme.InkText, TextAnchor.MiddleCenter);
        p._text.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Fill(p._text, 22f, 0f, 22f, 0f);
        ButtonStyle style = dark ? ButtonStyle.Secondary : ButtonStyle.Paper;
        p._prev = UiKit.IconButton(bg.transform, "left", null, () => p.Step(-1), style);
        p._prev.name = name + "_Prev";
        UiKit.At(p._prev, Anchor.Left, -1f, 0f, 22f, 24f);
        p._next = UiKit.IconButton(bg.transform, "right", null, () => p.Step(1), style);
        p._next.name = name + "_Next";
        UiKit.At(p._next, Anchor.Right, 1f, 0f, 22f, 24f);
        return p;
    }

    private void Step(int dir)
    {
        if (OnStep != null) OnStep(dir);
    }

    public void SetText(string value)
    {
        _text.text = UiKit.Ellipsis(value, _width - 48);
    }

    public bool Interactable
    {
        set
        {
            _prev.gameObject.SetActive(value);
            _next.gameObject.SetActive(value);
        }
    }
}
