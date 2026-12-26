using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 玩家隨身推理筆記本（N）：
/// - 自動記下只有自己知道的線索：敲門、驗屍、連線、階段變化、凍死與放逐公告；也可以寫下自己的推理。
/// - 開啟時仍可自由移動；會議期間會改停在左側，方便邊看聊天邊對照筆記。
/// </summary>
public class NoteBook : UiScreen
{
    private RectTransform _root;
    private RectTransform _page;
    private ChatBox _log;
    private bool _open;
    private bool _onLeft;

    public bool IsOpen { get { return _open; } }
    public int Unread { get; private set; }

    private void Awake()
    {
        _root = NewRoot(UiLayer.Modal, "Notebook");
        _root.SetAsFirstSibling();
        Image paper = UiKit.Panel(_root, "panel_paper", "Page");
        _page = (RectTransform)paper.transform;
        HudPrompts.Docks.Add(_page);

        UiKit.At(UiKit.Img(_page, WhArt.Ui("bookmark"), "Bookmark"), Anchor.TopLeft, 14f, 3f, 11f, 34f);
        UiKit.At(UiKit.Icon(_page, "notebook"), Anchor.TopLeft, 32f, -10f, 16f, 16f);
        UiKit.At(UiKit.Label(_page, "推理筆記", UiTheme.InkTitle, TextAnchor.MiddleLeft), Anchor.TopLeft, 53f, -10f, 100f, 16f);
        PixelButton close = UiKit.IconButton(_page, "cross", null, Close, ButtonStyle.Danger);
        close.name = "Btn_NotebookClose";
        close.ClickSound = null;
        UiKit.At(close, Anchor.TopRight, 5f, 5f, 24f, 24f);
        UiKit.TopBar(UiKit.Img(_page, WhArt.Ui("rule_paper"), "Rule"), 12f, 12f, -30f, 2f);

        _log = ChatBox.Create(_page, "Notebook", "寫下你的推理…", 400, true, "edit");
        UiKit.Fill(_log, 12f, 35f, 11f, 12f);
        _log.EmptyHint = "線索會自動記錄在這裡，\n也可以寫下自己的推理。";
        _log.OnSend = note => Write(UiTheme.Tag(UiTheme.InkGood, "・" + UiKit.Plain(note)));
        _page.gameObject.SetActive(false);
        Layout();
    }

    protected override void OnDestroy()
    {
        EscapeStack.Remove(Close);
        HudPrompts.Docks.Remove(_page);
        base.OnDestroy();
    }

    protected override void Layout()
    {
        if (_page == null) return;
        GameManager gm = GameManager.Instance;
        _onLeft = gm != null && gm.Board != null && gm.Board.IsOpen;
        float w = Mathf.Min(248f, UiRoot.Size.x * 0.46f);
        float h = Mathf.Min(UiRoot.Size.y - 112f, 262f);
        UiKit.At(_page, _onLeft ? Anchor.Left : Anchor.Right, _onLeft ? 10f : -10f, _onLeft ? -6f : 6f, w, h);
        PanelMotion.SetHome(_page, _page.anchoredPosition);
    }

    public void OnMatchStarted()
    {
        Unread = 0;
    }

    /// <summary>記錄系統線索（可含 Rich Text 色彩標記；玩家名稱由呼叫端帶入）。</summary>
    public void AppendSystemMessage(string message)
    {
        if (_log == null || string.IsNullOrEmpty(message)) return;
        Write(message);
        if (!_open) Unread++;
    }

    private void Write(string rich)
    {
        _log.AddRich(UiTheme.Tag(UiTheme.InkSoft, DateTime.Now.ToString("HH:mm:ss")) + " " + rich);
    }

    private void Update()
    {
        if (GameInput.KeyDown(KeyCode.N) && GameManager.Instance != null && GameManager.Instance.gameStart) Toggle();
    }

    public void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    public void Open()
    {
        if (_open) return;
        _open = true;
        Unread = 0;
        Layout();
        EscapeStack.Push(Close);
        PanelMotion.Open(_page, _onLeft ? -16f : 16f, 0f);
        _log.ScrollToEnd();
        Sfx.Play("ui_page", 0.7f);
    }

    public void Close()
    {
        if (!_open) return;
        _open = false;
        EscapeStack.Remove(Close);
        PanelMotion.Close(_page, false, _onLeft ? -14f : 14f, 0f);
        Sfx.Play("ui_page", 0.5f, 0.85f);
    }
}
