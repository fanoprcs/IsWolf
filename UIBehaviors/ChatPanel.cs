using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 對局中的私密文字頻道（左下角）：狼人夜聊、亡者低語與賽後閒聊共用。
/// - 只有本地玩家有權使用的頻道才會出現；會議中的公開聊天在會議桌面板內。
/// - 收起時以未讀數與 5 秒的單行預覽提醒，不長時間遮住地圖。
/// - 不需要鎖定移動：打字時 GameInput 會自動停用所有遊戲操作。
/// </summary>
public class ChatPanel : UiScreen
{
    private const float PeekSeconds = 5f;

    private readonly Dictionary<ChatChannel, List<ChatLine>> _logs = new Dictionary<ChatChannel, List<ChatLine>>();
    private RectTransform _root;
    private RectTransform _dock;
    private Image _titleIcon;
    private Text _title;
    private ChatBox _chat;
    private RectTransform _peek;
    private CanvasGroup _peekGroup;
    private Text _peekText;
    private ChatChannel _channel;
    private float _peekUntil;
    private bool _available;
    private bool _open;

    public bool Available { get { return _available; } }
    public bool IsOpen { get { return _open; } }
    public int Unread { get; private set; }

    private void Awake()
    {
        foreach (ChatChannel c in new[] { ChatChannel.Discussion, ChatChannel.Wolf, ChatChannel.Ghost }) _logs[c] = new List<ChatLine>();
        _root = NewRoot(UiLayer.Panel, "ChatDock");

        Image panel = UiKit.Panel(_root, "panel_dark", "Dock");
        _dock = UiKit.At((RectTransform)panel.transform, Anchor.BottomLeft, UiTheme.Pad, 64f, 248f, 152f);
        HudPrompts.Docks.Add(_dock);
        Image head = UiKit.Solid(_dock, UiTheme.WithAlpha(UiTheme.Ink, 0.55f), "Head");
        UiKit.TopBar(head, 2f, 2f, -2f, 20f);
        _titleIcon = UiKit.At(UiKit.Icon(head.transform, "paw", "ChannelIcon"), Anchor.Left, 5f, 0f, 16f, 16f);
        _title = UiKit.At(UiKit.Label(head.transform, string.Empty, UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Body, "Channel"), Anchor.Left, 25f, 1f, 180f, 16f);
        PixelButton close = UiKit.IconButton(_dock, "down", "收起（Esc）", Close);
        close.name = "Btn_ChatClose";
        close.ClickSound = "ui_back";
        UiKit.At(close, Anchor.TopRight, 3f, 4f, 24f, 24f);
        _chat = ChatBox.Create(_dock, "Private", string.Empty, GameManager.MaxChatLength);
        UiKit.Fill(_chat, 8f, 25f, 7f, 7f);
        _chat.OnSend = Send;
        _dock.gameObject.SetActive(false);

        Image strip = UiKit.Panel(_root, "panel_hud", "Peek", false);
        _peek = UiKit.At((RectTransform)strip.transform, Anchor.BottomLeft, UiTheme.Pad, 62f, 200f, 22f);
        _peekGroup = UiKit.Group(strip);
        _peekGroup.alpha = 0f;
        _peekGroup.blocksRaycasts = false;
        _peekText = UiKit.Label(strip.transform, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft);
        _peekText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.Fill(_peekText, 8f, 0f, 8f, 0f);
        GameEventBus.OnChatReceived += OnChat;
        Layout();
    }

    protected override void OnDestroy()
    {
        GameEventBus.OnChatReceived -= OnChat;
        EscapeStack.Remove(Close);
        HudPrompts.Docks.Remove(_dock);
        base.OnDestroy();
    }

    protected override void Layout()
    {
        if (_dock == null) return;
        float w = Mathf.Min(256f, UiRoot.Size.x - 230f), h = Mathf.Clamp(UiRoot.Size.y - 196f, 132f, 190f);
        UiKit.At(_dock, Anchor.BottomLeft, UiTheme.Pad, 64f, w, h);
        PanelMotion.SetHome(_dock, new Vector2(8f, 64f));
    }

    private static string TitleOf(ChatChannel c)
    {
        return c == ChatChannel.Wolf ? "狼群夜聊" : c == ChatChannel.Ghost ? "亡者低語" : "賽後閒聊";
    }

    private static string IconOf(ChatChannel c)
    {
        return c == ChatChannel.Wolf ? "paw" : c == ChatChannel.Ghost ? "ghost" : "chat";
    }

    private static Color ColorOf(ChatChannel c)
    {
        return c == ChatChannel.Wolf ? UiTheme.Wolf : c == ChatChannel.Ghost ? UiTheme.Ice : UiTheme.Gold;
    }

    /// <summary>目前階段本地玩家可用的私密頻道；沒有則回傳 false。</summary>
    private static bool Resolve(GameManager gm, out ChatChannel channel)
    {
        channel = ChatChannel.Discussion;
        PlayerSlotData me = gm.GetLocalPlayerData();
        if (me == null || !gm.gameStart) return false;
        switch (gm.CurrentPhase)
        {
            case GamePhase.gameOver:
                return true;
            case GamePhase.night:
            case GamePhase.day:
                if (!me.IsAlive)
                {
                    channel = ChatChannel.Ghost;
                    return true;
                }
                channel = ChatChannel.Wolf;
                return me.IsWolf && gm.CurrentPhase == GamePhase.night;
            default:
                return false; // 會議與遺言有自己的聊天區
        }
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        ChatChannel channel;
        bool available = Resolve(gm, out channel);
        if (available != _available || (available && channel != _channel)) Switch(available, channel);

        float left = _peekUntil - Time.unscaledTime;
        _peekGroup.alpha = _open || !_available ? 0f : Mathf.Clamp01(left / 0.3f);
        if (!_available || GameInput.Blocked || GameInput.Typing || _chat.JustSubmitted) return;
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || GameInput.KeyDown(KeyCode.Return))
        {
            if (!_open) Open();
            _chat.Focus();
        }
    }

    private void Switch(bool available, ChatChannel channel)
    {
        _available = available;
        Unread = 0;
        _peekUntil = 0f;
        if (!available)
        {
            Close();
            return;
        }
        _channel = channel;
        _title.text = TitleOf(channel);
        _title.color = ColorOf(channel);
        _titleIcon.sprite = WhArt.Icon(IconOf(channel));
        _chat.Clear();
        _chat.EmptyHint = channel == ChatChannel.Wolf ? "只有狼人看得見這裡的訊息。" : channel == ChatChannel.Ghost ? "只有亡者聽得見這裡的低語。" : "對局結束，自由聊聊吧。";
        _chat.Placeholder = channel == ChatChannel.Wolf ? "與狼群密談" : channel == ChatChannel.Ghost ? "對亡者低語" : "輸入訊息";
        foreach (ChatLine line in _logs[channel]) Append(line);
    }

    private void Append(ChatLine line)
    {
        _chat.AddMessage(line.Sender, line.Text, line.IsLocal ? UiTheme.Gold : ColorOf(line.Channel));
    }

    private void OnChat(ChatLine line)
    {
        List<ChatLine> log = _logs[line.Channel];
        // 會議討論不帶進賽後閒聊，只保留結束後的訊息
        if (line.Channel == ChatChannel.Discussion && (GameManager.Instance == null || GameManager.Instance.CurrentPhase != GamePhase.gameOver)) return;
        log.Add(line);
        if (log.Count > 80) log.RemoveAt(0);
        if (!_available || line.Channel != _channel) return;
        Append(line);
        if (_open || line.IsLocal) return;
        Unread++;
        _peekUntil = Time.unscaledTime + PeekSeconds;
        string text = UiKit.Ellipsis(UiKit.Plain(line.Sender) + "　" + UiKit.Plain(line.Text), 220);
        _peekText.text = text;
        _peekText.color = ColorOf(line.Channel);
        _peek.sizeDelta = new Vector2((UiKit.TextWidth(text) + 19) & ~1, 22f);
        Sfx.Play("ui_toast", 0.3f, 1.2f);
    }

    private void Send(string text)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        if (_channel == ChatChannel.Wolf) gm.SendWolfNightChat(text);
        else if (_channel == ChatChannel.Ghost && gm.CurrentPhase != GamePhase.gameOver) gm.SendGhostChat(text);
        else gm.SendDiscussionChat(text);
    }

    public void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    public void Open()
    {
        if (_open || !_available) return;
        _open = true;
        Unread = 0;
        _peekUntil = 0f;
        EscapeStack.Push(Close);
        PanelMotion.Open(_dock, 0f, -10f);
        _chat.ScrollToEnd();
        Sfx.Play("ui_open", 0.5f);
    }

    public void Close()
    {
        if (!_open) return;
        _open = false;
        EscapeStack.Remove(Close);
        PanelMotion.Close(_dock);
        Sfx.Play("ui_close", 0.45f);
    }
}
