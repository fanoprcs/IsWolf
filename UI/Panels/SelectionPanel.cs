using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 對象選擇面板（獵人瞄準、工程師選房共用）：先點選、再按確認，兩段式操作避免誤觸。
/// </summary>
public class SelectionPanel
{
    public struct Entry
    {
        public int Id;
        public Sprite Portrait;
        public string Title;
        public string Subtitle;
        public bool Enabled;
        public bool Dead;
    }

    private const int CellWidth = 126;
    private const int CellHeight = 44;
    private const int Gap = 4;

    private static SelectionPanel _current;

    private readonly RectTransform _root;
    private readonly RectTransform _window;
    private readonly PixelButton _confirm;
    private readonly Dictionary<int, PixelButton> _cells = new Dictionary<int, PixelButton>();
    private Action _closed;
    private int _picked;
    private bool _hasPick;

    public bool IsOpen { get { return _root != null && _current == this; } }

    public static SelectionPanel Open(string title, string subtitle, List<Entry> entries, string confirmLabel, bool danger, Action<int> confirm, Action closed)
    {
        CloseCurrent();
        _current = new SelectionPanel(title, subtitle, entries, confirmLabel, danger, confirm, closed);
        return _current;
    }

    /// <summary>關閉目前開啟的選擇面板（離開對局、陣亡、階段切換）。</summary>
    public static void CloseCurrent()
    {
        if (_current != null) _current.Close();
    }

    private SelectionPanel(string title, string subtitle, List<Entry> entries, string confirmLabel, bool danger, Action<int> confirm, Action closed)
    {
        _closed = closed;
        _root = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Panel), "SelectionPanel"));
        UiKit.Fill(UiKit.Solid(_root, UiTheme.WithAlpha(UiTheme.Ink, 0.5f), "Dim", true), -4f, -4f, -4f, -4f);

        int cols = Mathf.Clamp(entries.Count, 1, 3);
        int rows = (entries.Count + 2) / 3;
        int gridW = 3 * CellWidth + 2 * Gap;
        int gridH = rows * CellHeight + (rows - 1) * Gap;
        int w = gridW + 48, h = 20 + 22 + gridH + 16 + 12 + 26 + 16;
        RectTransform body = UiKit.Window(_root, title, danger ? "crosshair" : "link", w, h, Close, out _window);

        UiKit.TopBar(UiKit.Label(body, subtitle, UiTheme.Paper, TextAnchor.MiddleCenter), 0f, 0f, 2f, 18f);
        Image paper = UiKit.Panel(body, "panel_paper", "Sheet");
        UiKit.TopBar(paper, 0f, 0f, -22f, gridH + 16f);

        int left = (gridW - (cols * CellWidth + (cols - 1) * Gap)) / 2;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            PixelButton cell = UiKit.Tile(paper.transform, "row_", () => Pick(e.Id), "Entry_" + e.Id);
            UiKit.At(cell, Anchor.TopLeft, 8f + left + (i % 3) * (CellWidth + Gap), -8f - (i / 3) * (CellHeight + Gap), CellWidth, CellHeight);
            if (e.Portrait != null)
            {
                Image bust = UiKit.At(UiKit.Img(cell.Content, e.Portrait, "Bust"), Anchor.BottomLeft, 4f, 2f, 40f, 40f);
                if (!e.Enabled) bust.color = new Color(1f, 1f, 1f, 0.55f);
                if (e.Dead)
                {
                    bust.color = new Color(0.55f, 0.5f, 0.55f, 0.75f);
                    UiKit.At(UiKit.Img(cell.Content, WhArt.Ui("cross_dead"), "Dead"), Anchor.BottomLeft, 9f, 7f, 30f, 30f);
                }
            }
            else
            {
                Image icon = UiKit.At(UiKit.Icon(cell.Content, "home"), Anchor.Left, 16f, 0f, 16f, 16f);
                icon.color = new Color(1f, 1f, 1f, 0.6f);
            }
            Color main = e.Enabled ? UiTheme.InkText : UiTheme.InkSoft;
            UiKit.At(UiKit.Label(cell.Content, UiKit.Ellipsis(UiKit.Plain(e.Title), 74), main, TextAnchor.MiddleLeft), Anchor.TopLeft, 48f, -6f, 76f, 16f);
            Text sub = UiKit.At(UiKit.Label(cell.Content, string.Empty, UiTheme.InkSoft, TextAnchor.MiddleLeft), Anchor.TopLeft, 48f, -22f, 76f, 16f);
            UiKit.FitName(sub, e.Subtitle, 74, cell);
            cell.interactable = e.Enabled;
            _cells[e.Id] = cell;
        }

        PixelButton cancel = UiKit.Button(body, ButtonStyle.Secondary, "取消", "cross", Close, "Btn_SelectCancel");
        cancel.ClickSound = "ui_back";
        UiKit.At(cancel, Anchor.BottomLeft, 0f, 0f, 96f, 26f);
        _confirm = UiKit.Button(body, danger ? ButtonStyle.Danger : ButtonStyle.Teal, confirmLabel, danger ? "crosshair" : "link", () =>
        {
            if (!_hasPick) return;
            int id = _picked;
            Close();
            confirm(id);
        }, "Btn_SelectConfirm");
        _confirm.ClickSound = "ui_confirm";
        _confirm.interactable = false;
        UiKit.At(_confirm, Anchor.BottomRight, 0f, 0f, 150f, 26f);

        // 只有一個可選對象時直接選好，仍需再按一次確認
        int only = -1, count = 0;
        foreach (Entry e in entries)
        {
            if (!e.Enabled) continue;
            only = e.Id;
            count++;
        }
        if (count == 1) Pick(only);

        EscapeStack.Push(Close);
        PanelMotion.Open(_window);
        Sfx.Play("ui_open", 0.7f);
    }

    private void Pick(int id)
    {
        _picked = id;
        _hasPick = true;
        foreach (KeyValuePair<int, PixelButton> kv in _cells) kv.Value.Picked = kv.Key == id;
        _confirm.interactable = true;
    }

    public void Close()
    {
        if (_current != this) return;
        _current = null;
        EscapeStack.Remove(Close);
        if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
        Action closed = _closed;
        _closed = null;
        if (closed != null) closed();
    }
}
