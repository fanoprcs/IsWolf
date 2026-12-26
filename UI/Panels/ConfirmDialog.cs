using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>確認視窗：用於離開對局、離開遊戲等無法復原的操作。</summary>
public class ConfirmDialog
{
    private static ConfirmDialog _open;

    private readonly RectTransform _dim;
    private readonly RectTransform _window;

    public static void Ask(string title, string message, string okLabel, string okIcon, ButtonStyle okStyle, Action ok)
    {
        Dismiss();
        _open = new ConfirmDialog(title, message, okLabel, okIcon, okStyle, ok);
    }

    /// <summary>取消目前的確認視窗（換場後原本的問題已經不成立）。</summary>
    public static void Dismiss()
    {
        if (_open != null) _open.Close();
    }

    private ConfirmDialog(string title, string message, string okLabel, string okIcon, ButtonStyle okStyle, Action ok)
    {
        _dim = (RectTransform)UiKit.Fill(UiKit.Solid(UiRoot.FullLayer(UiLayer.Modal), UiTheme.WithAlpha(UiTheme.Ink, 0.6f), "ConfirmDim", true)).transform;
        _dim.SetAsLastSibling();
        // 確認視窗與其他 Modal 共用圖層，放在 Safe 之後才會蓋過先前的面板
        RectTransform host = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Modal), "ConfirmHost"));
        _dim.SetParent(host, false);
        Image panel = UiKit.Panel(host, "panel_wood", "Confirm");
        _window = UiKit.At((RectTransform)panel.transform, Anchor.Center, 0f, 8f, 300f, 128f);
        _window.gameObject.AddComponent<ToastLayer.CenterWindow>();
        UiKit.At(UiKit.Icon(_window, "warning"), Anchor.TopLeft, 20f, -20f, 16f, 16f);
        UiKit.At(UiKit.Label(_window, title, UiTheme.Gold), Anchor.TopLeft, 42f, -21f, 230f, 16f);
        Text body = UiKit.Label(_window, message, UiTheme.Paper);
        UiKit.Flow(body, 260f);
        UiKit.At(body, Anchor.TopLeft, 20f, -44f, 260f, 34f);

        PixelButton cancel = UiKit.Button(_window, ButtonStyle.Secondary, "取消", "cross", Close, "Btn_Cancel");
        cancel.ClickSound = "ui_back";
        UiKit.At(cancel, Anchor.BottomLeft, 18f, 15f, 100f, 26f);
        PixelButton confirm = UiKit.Button(_window, okStyle, okLabel, okIcon, () =>
        {
            Close();
            ok();
        }, "Btn_Confirm");
        confirm.ClickSound = "ui_confirm";
        UiKit.At(confirm, Anchor.BottomRight, -18f, 15f, 140f, 26f);
        EscapeStack.Push(Close);
        PanelMotion.Open(_window);
        Sfx.Play("ui_open", 0.7f);
    }

    private void Close()
    {
        EscapeStack.Remove(Close);
        if (_open == this) _open = null;
        if (_window == null) return;
        UnityEngine.Object.Destroy(_window.parent.gameObject);
    }
}
