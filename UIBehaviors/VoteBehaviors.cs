using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 會議桌（討論與投票）：
/// - 左側為 3x3 玩家卡，角色在卡片裡呼吸、說話；右側為會議聊天與操作。
/// - 討論階段只能討論與同意提前投票；投票階段先選卡片、再按確認，兩段式避免誤投。
/// - 開票時每一票的頭像逐一飛向目標卡片，最後公布結果。全程以 SlotIndex 索引。
/// - 可收起（Q）查看大廳裡的眾人，再隨時展開。
/// </summary>
public class VoteBehaviors : UiScreen
{
    private enum BoardMode { Closed, Discussion, Voting, Tally }

    private const int CardW = 96;
    private const int CardH = 88;
    private const int GapX = 6;
    private const int GridW = CardW * 3 + GapX * 2;
    private const int ColumnGap = 10;
    private const int Nobody = -2;
    private const int Abstain = -1;
    private const float AbstainLabel = 74f;
    private const float DimAlpha = 0.78f;

    private sealed class Card
    {
        public PlayerSlotData Data;
        public PixelButton Tile;
        public UiCharacter Figure;
        public Text Name;
        public Text Room;
        public Image Status;
        public Image Cross;
        public Image Seal;
        public UiSpriteAnim Voice;
        public UiSpriteAnim Talk;
        public RectTransform Tray;
        public Text Tally;
        public float TalkUntil;
        public float SealAt = -1f;
        public string Skin;
        public string StatusIcon;
    }

    private GameManager _gm;
    private RectTransform _root;
    private Image _dim;
    private RectTransform _board;
    private Text _ribbon;
    private Image _ribbonImage;
    private RectTransform _grid;
    private RectTransform _strip;
    private Text _stripText;
    private RectTransform _abstainTray;
    private RectTransform _side;
    private Text _sideTitle;
    private ChatBox _chat;
    private PixelButton _skip;
    private PixelButton _abstain;
    private PixelButton _confirm;
    private PixelButton _collapse;
    private PixelButton _expand;
    private PhaseSplash _verdict;
    private readonly List<Card> _cards = new List<Card>();

    private BoardMode _mode;
    private bool _collapsed;
    private int _pick = Nobody;
    private int _lastSecond = -1;
    private int _logDay = -1;
    private readonly HashSet<int> _announced = new HashSet<int>();
    private float _dimAlpha;

    /// <summary>會議桌目前遮住場景的程度（0..1）。</summary>
    public float Presence { get { return _mode == BoardMode.Closed ? 0f : _dimAlpha / DimAlpha; } }
    /// <summary>會議桌是否正展開顯示。</summary>
    public bool IsOpen { get { return _mode != BoardMode.Closed && !_collapsed; } }

    // ---------- 建立 ----------

    private void Awake()
    {
        _root = NewRoot(UiLayer.Meeting, "MeetingBoard");
        _dim = UiKit.Fill(UiKit.Solid(_root, UiTheme.WithAlpha(UiTheme.Ink, 0f), "Dim", true), -4f, -4f, -4f, -4f);
        _board = UiKit.Node(_root, "Board");

        _ribbon = UiKit.Ribbon(_board, string.Empty, 236f, out _ribbonImage);
        _collapse = UiKit.IconButton(_board, "map", "收起會議桌，看看大廳（Q）", ToggleCollapse);
        _collapse.name = "Btn_BoardCollapse";
        _grid = UiKit.Node(_board, "Cards");

        Image strip = UiKit.Panel(_board, "panel_hud", "Status", false);
        _strip = (RectTransform)strip.transform;
        _stripText = UiKit.Label(_strip, string.Empty, UiTheme.Paper, TextAnchor.MiddleCenter);
        UiKit.Fill(_stripText, 8f, 0f, 8f, 0f);
        _abstainTray = UiKit.At(UiKit.Node(_strip, "AbstainTray"), Anchor.BottomLeft, AbstainLabel, 1f, GridW - AbstainLabel - 6f, 28f);

        Image side = UiKit.Panel(_board, "panel_dark", "Side");
        _side = (RectTransform)side.transform;
        Image head = UiKit.Solid(_side, UiTheme.WithAlpha(UiTheme.Ink, 0.55f), "Head");
        UiKit.TopBar(head, 2f, 2f, -2f, 20f);
        UiKit.At(UiKit.Icon(head.transform, "chat"), Anchor.Left, 6f, 0f, 16f, 16f);
        _sideTitle = UiKit.At(UiKit.Label(head.transform, "會議紀錄", UiTheme.Gold, TextAnchor.MiddleLeft), Anchor.Left, 26f, 1f, 160f, 16f);
        _chat = ChatBox.Create(_side, "Meeting", "發言", GameManager.MaxChatLength);
        UiKit.Fill(_chat, 8f, 25f, 7f, 7f);
        _chat.EmptyHint = "說出你昨晚看到、聽到的事。";
        _chat.OnSend = text => _gm.SendDiscussionChat(text);

        _skip = UiKit.Button(_board, ButtonStyle.Primary, "同意提前投票", "vote", () => _gm.RequestSkipDiscussion(), "Btn_SkipDiscussion");
        _abstain = UiKit.Button(_board, ButtonStyle.Secondary, "棄票", "tie", () => Pick(Abstain), "Btn_Abstain");
        _confirm = UiKit.Button(_board, ButtonStyle.Danger, "放逐", "vote", Submit, "Btn_ConfirmVote");
        _confirm.ClickSound = null;

        _expand = UiKit.Button(_root, ButtonStyle.Primary, "展開會議桌（Q）", "people", ToggleCollapse, "Btn_BoardExpand");
        UiKit.At(_expand, Anchor.Bottom, 0f, 14f, _expand.IdealWidth, 27f);
        _verdict = PhaseSplash.Create(UiKit.Fill(UiKit.Node(_root, "Verdict")));

        _board.gameObject.SetActive(false);
        _expand.gameObject.SetActive(false);
        _root.gameObject.SetActive(false);
        GameEventBus.OnChatReceived += OnChat;
        ToastLayer.Redirect = ShowNotice;
    }

    /// <summary>會議進行中，系統提示直接寫進會議紀錄，不另外彈出蓋住卡片。</summary>
    private bool ShowNotice(string message, Color color)
    {
        if (!IsOpen) return false;
        _chat.AddNotice(message, color == UiTheme.PaperDim ? UiTheme.Paper : color);
        Sfx.Play("ui_toast", 0.4f);
        return true;
    }

    protected override void OnDestroy()
    {
        GameEventBus.OnChatReceived -= OnChat;
        ToastLayer.Redirect = null;
        base.OnDestroy();
    }

    /// <summary>依對局名冊建立玩家卡（人數不足 9 人時只顯示實際玩家）。</summary>
    public void InitializeRoster()
    {
        _gm = GameManager.Instance;
        if (_gm == null) return;
        foreach (Card c in _cards) Destroy(c.Tile.gameObject);
        _cards.Clear();
        IReadOnlyList<PlayerSlotData> players = _gm.GetAllPlayers();
        for (int slot = 0; slot < players.Count && slot < GameConfig.MaxPlayers; slot++) _cards.Add(NewCard(players[slot]));
        Layout();
    }

    private Card NewCard(PlayerSlotData p)
    {
        int slot = p.SlotIndex;
        Card c = new Card { Data = p, Skin = "card_" };
        c.Tile = UiKit.Tile(_grid, "card_", () => Pick(slot), "Card_" + slot);
        RectTransform window = UiKit.At(UiKit.Node(c.Tile.Content, "Window"), Anchor.TopLeft, 5f, -5f, CardW - 10, CardH - 28);
        window.gameObject.AddComponent<RectMask2D>();
        c.Figure = UiCharacter.Create(window, p.SkinId);
        RectTransform frt = (RectTransform)c.Figure.transform;
        frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0f);
        frt.anchoredPosition = new Vector2(0f, 5f);

        c.Room = UiKit.Outlined(UiKit.Label(window, p.RoomNumberDisplay + " 號房", UiTheme.PaperDim, TextAnchor.UpperLeft));
        c.Room.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(c.Room, Anchor.TopLeft, 3f, -1f, 50f, 16f);
        c.Status = UiKit.At(UiKit.Icon(window, "check", "Status"), Anchor.TopRight, -2f, -2f, 16f, 16f);
        c.Cross = UiKit.At(UiKit.Img(window, WhArt.Ui("cross_dead"), "Cross"), Anchor.Center, 0f, 0f, 30f, 30f);
        c.Talk = UiSpriteAnim.Create(window, "fx", "emote_talk", 0.16f, "Talk");
        UiKit.At(c.Talk, Anchor.Center, 24f, 16f, 20f, 22f);
        c.Voice = UiSpriteAnim.Create(window, "fx", "emote_voice", 0.14f, "Voice");
        UiKit.At(c.Voice, Anchor.Center, -26f, 10f, 20f, 22f);
        c.Seal = UiKit.At(UiKit.Img(window, WhArt.Ui("seal"), "Seal"), Anchor.BottomRight, -2f, 2f, 24f, 24f);
        c.Tray = UiKit.At(UiKit.Node(window, "Tray"), Anchor.BottomLeft, 1f, 0f, CardW - 12, 28f);
        c.Name = UiKit.Label(c.Tile.Content, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleCenter, UiTheme.Body, "Name");
        UiKit.FitName(c.Name, p.NickName, CardW - 14, c.Tile);
        c.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(c.Name, Anchor.Bottom, 0f, 5f, CardW - 10, 16f);
        c.Tally = UiKit.Outlined(UiKit.Label(window, string.Empty, UiTheme.Gold, TextAnchor.UpperRight, UiTheme.Title, "Tally"));
        c.Tally.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(c.Tally, Anchor.TopRight, -4f, 0f, 40f, 28f);
        return c;
    }

    protected override void Layout()
    {
        if (_board == null) return;
        Vector2Int size = UiRoot.Size;
        float w = Mathf.Min(size.x - 16f, 660f), h = Mathf.Min(size.y - 12f, 360f);
        UiKit.At(_board, Anchor.Center, 0f, 0f, w, h);
        PanelMotion.SetHome(_board, Vector2.zero);
        bool roomy = h >= 344f;
        float top = roomy ? 36f : 32f, gapY = roomy ? 4f : 2f;
        UiKit.At(_ribbonImage, Anchor.Top, 0f, 0f, 236f, 28f);
        UiKit.At(_collapse, Anchor.TopLeft, 0f, -2f, 26f, 26f);
        float gridH = CardH * 3 + gapY * 2;
        UiKit.At(_grid, Anchor.TopLeft, 0f, -top, GridW, gridH);
        for (int i = 0; i < _cards.Count; i++)
        {
            UiKit.At(_cards[i].Tile, Anchor.TopLeft, (i % 3) * (CardW + GapX), -(i / 3) * (CardH + gapY), CardW, CardH);
        }
        float stripTop = top + gridH + 4f;
        UiKit.At(_strip, Anchor.TopLeft, 0f, -stripTop, GridW, Mathf.Min(26f, h - stripTop));

        float sx = GridW + ColumnGap, sw = w - sx;
        UiKit.At(_side, Anchor.TopLeft, sx, -top, sw, h - top - 32f);
        UiKit.At(_skip, Anchor.BottomLeft, sx, 0f, sw, 27f);
        float left = Mathf.Min(84f, Mathf.Round(sw * 0.36f));
        UiKit.At(_abstain, Anchor.BottomLeft, sx, 0f, left, 27f);
        UiKit.At(_confirm, Anchor.BottomLeft, sx + left + 4f, 0f, sw - left - 4f, 27f);
    }

    // ---------- 模式 ----------

    public void EnterDiscussionMode()
    {
        _mode = BoardMode.Discussion;
        Begin();
        if (_logDay != _gm.CurrentDay)
        {
            // 前幾天的發言會留著，隨時可以往上翻；每場會議只公布新的死訊
            _logDay = _gm.CurrentDay;
            _chat.AddNotice("—— " + GameConfig.GetDayLabel(_gm.CurrentDay) + "的會議 ——", UiTheme.PaperDim);
            foreach (PlayerSlotData p in _gm.GetAllPlayers())
            {
                if (!p.IsAlive && _announced.Add(p.ActorNumber)) _chat.AddNotice(p.CauseOfDeath == DeathCause.Disconnect ? UiKit.Plain(p.NickName) + " 已離開山莊。" : UiKit.Plain(p.NickName) + " 已經死亡。", UiTheme.Danger);
            }
        }
    }

    public void EnterVotingMode()
    {
        _mode = BoardMode.Voting;
        Begin();
        _chat.AddNotice("投票開始，請選出要放逐的人。", UiTheme.Amber);
    }

    private void Begin()
    {
        _gm = GameManager.Instance;
        if (_cards.Count == 0) InitializeRoster();
        _pick = Nobody;
        _collapsed = false;
        _lastSecond = -1;
        foreach (Card c in _cards)
        {
            c.Seal.gameObject.SetActive(false);
            c.SealAt = -1f;
            c.Tally.text = string.Empty;
            UiKit.Clear(c.Tray);
        }
        UiKit.Clear(_abstainTray);
        _stripText.alignment = TextAnchor.MiddleCenter;
        bool wasOpen = _root.gameObject.activeSelf && _board.gameObject.activeSelf;
        _root.gameObject.SetActive(true);
        _expand.gameObject.SetActive(false);
        Layout();
        RefreshCards();
        RefreshControls();
        if (!wasOpen)
        {
            ToastLayer.Clear(); // 之後的通知改寫進會議紀錄
            PanelMotion.Open(_board, 0f, -14f, 0.22f);
        }
        _chat.Placeholder = _gm.isPlayerAlive ? "發言（Enter）" : "亡者低語（只有亡者看得見）";
        _chat.ScrollToEnd();
    }

    public void CloseVotePanel()
    {
        if (_mode == BoardMode.Closed) return;
        _mode = BoardMode.Closed;
        _collapsed = false;
        _dimAlpha = 0f;
        _verdict.Cancel();
        _expand.gameObject.SetActive(false);
        _board.gameObject.SetActive(false);
        _root.gameObject.SetActive(false);
    }

    public void ToggleCollapse()
    {
        if (_mode == BoardMode.Closed || _mode == BoardMode.Tally) return;
        _collapsed = !_collapsed;
        _expand.gameObject.SetActive(_collapsed);
        if (_collapsed)
        {
            PanelMotion.Close(_board, false, 0f, -14f, 0.14f);
            Sfx.Play("ui_close", 0.6f);
        }
        else
        {
            PanelMotion.Open(_board, 0f, -14f, 0.18f);
            Sfx.Play("ui_open", 0.6f);
        }
    }

    // ---------- 狀態 ----------

    public void MarkPlayerVoted(int voterSlotIndex, bool instant = false)
    {
        if (voterSlotIndex < 0 || voterSlotIndex >= _cards.Count) return;
        Card c = _cards[voterSlotIndex];
        c.Seal.gameObject.SetActive(true);
        c.SealAt = instant ? -1f : Time.unscaledTime;
        if (!instant) Sfx.Play("vote_stamp", 0.55f, Random.Range(0.95f, 1.06f));
        RefreshControls();
    }

    private void RefreshCards()
    {
        foreach (Card c in _cards)
        {
            bool dead = !c.Data.IsAlive;
            string skin = dead ? "card_dead_" : c.Data.ActorNumber == _gm.LocalActorNumber ? "card_self_" : "card_";
            if (c.Skin != skin)
            {
                c.Skin = skin;
                c.Tile.SetSkin(skin);
            }
            c.Figure.Speed = dead ? 0f : 1f;
            c.Figure.Tint = dead ? new Color(0.34f, 0.32f, 0.42f, 1f) : Color.white;
            c.Cross.enabled = dead;
            c.Room.color = dead ? UiTheme.Disabled : UiTheme.PaperDim;
            bool votable = _mode == BoardMode.Voting && !dead && _gm.isPlayerAlive && !_gm.HasVoted(_gm.LocalSlotIndex);
            c.Tile.interactable = votable;
            c.Tile.Picked = _pick == c.Data.SlotIndex;
            c.Name.color = c.Tile.Picked ? UiTheme.InkText : dead ? UiTheme.Disabled : UiTheme.PaperBright;
        }
    }

    /// <summary>依目前階段與本地玩家狀態更新操作按鈕、提示與卡片。</summary>
    public void RefreshControls()
    {
        if (_mode == BoardMode.Closed || _gm == null) return;
        bool alive = _gm.isPlayerAlive;
        bool voted = _gm.HasVoted(_gm.LocalSlotIndex);
        bool discuss = _mode == BoardMode.Discussion;
        bool voting = _mode == BoardMode.Voting && alive && !voted;
        _skip.gameObject.SetActive(discuss || (_mode == BoardMode.Voting && !voting));
        _abstain.gameObject.SetActive(voting);
        _confirm.gameObject.SetActive(voting);

        int total = _gm.AlivePeopleCount(), done = 0;
        foreach (PlayerSlotData p in _gm.GetAllPlayers())
        {
            if (p.IsAlive && _gm.HasVoted(p.SlotIndex)) done++;
        }
        if (discuss)
        {
            string count = "（" + _gm.SkipVoteCount + "／" + _gm.SkipVoteNeeded + "）";
            _skip.Label = !alive ? "等待眾人討論" + count : (_gm.HasLocalSkipVote ? "已同意提前投票" : "同意提前投票") + count;
            _skip.interactable = alive && !_gm.HasLocalSkipVote;
            _stripText.text = alive ? "自由討論，過半數同意即可提前投票" : "你已死亡，只能旁聽會議";
        }
        else if (_mode == BoardMode.Voting)
        {
            _abstain.Picked = _pick == Abstain;
            _confirm.interactable = _pick != Nobody;
            PlayerSlotData target = _pick >= 0 ? _gm.GetPlayerDataBySlot(_pick) : null;
            int room = Mathf.Max(40, (int)((RectTransform)_confirm.transform).sizeDelta.x - 76);
            _confirm.Label = _pick == Abstain ? "確定棄票" : target != null ? "放逐 " + UiKit.Ellipsis(UiKit.Plain(target.NickName), room) : "放逐…";
            _skip.Label = (alive ? "選票已封存" : "等待眾人投票") + "（" + done + "／" + total + "）";
            _skip.interactable = false;
            _stripText.text = !alive ? "你已死亡，無法投票" : voted ? "等待其他人投下選票" : _pick == Nobody ? "點選一張卡片，再按下確認" : "確認後無法更改";
        }
        else
        {
            if (_abstainTray.childCount == 0) _stripText.text = "開票中";
        }
        RefreshCards();
    }

    private void Pick(int slot)
    {
        if (_mode != BoardMode.Voting || !_gm.isPlayerAlive || _gm.HasVoted(_gm.LocalSlotIndex)) return;
        PlayerSlotData target = slot >= 0 ? _gm.GetPlayerDataBySlot(slot) : null;
        if (slot >= 0 && (target == null || !target.IsAlive)) return;
        _pick = _pick == slot ? Nobody : slot;
        RefreshControls();
    }

    private void Submit()
    {
        if (_mode != BoardMode.Voting || _pick == Nobody) return;
        int slot = _pick;
        _pick = Nobody;
        _gm.SubmitVote(slot);
        RefreshControls();
    }

    private void OnChat(ChatLine line)
    {
        if (_mode == BoardMode.Closed || line.Channel == ChatChannel.Wolf) return;
        if (line.Channel == ChatChannel.Ghost)
        {
            _chat.AddMessage(line.Sender + "（亡者）", line.Text, UiTheme.Ice);
            return;
        }
        _chat.AddMessage(line.Sender, line.Text, line.IsLocal ? UiTheme.Teal : UiTheme.Gold);
        foreach (Card c in _cards)
        {
            if (c.Data.ActorNumber == line.Actor) c.TalkUntil = Time.unscaledTime + 1.6f + line.Text.Length * 0.05f;
        }
        if (!line.IsLocal && IsOpen) Sfx.Play("ui_type", 0.5f, 0.8f);
    }

    private void Update()
    {
        if (_mode == BoardMode.Closed || _gm == null) return;
        _dimAlpha = Mathf.MoveTowards(_dimAlpha, _collapsed ? 0f : DimAlpha, Time.unscaledDeltaTime * 4.5f);
        _dim.color = UiTheme.WithAlpha(UiTheme.Ink, _dimAlpha);
        _dim.raycastTarget = !_collapsed;
        if (GameInput.KeyDown(KeyCode.Q)) ToggleCollapse();
        if (!_collapsed && !GameInput.Blocked && !GameInput.Typing && !_chat.JustSubmitted && !EscapeStack.Any &&
            (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || GameInput.KeyDown(KeyCode.Return))) _chat.Focus();

        int sec = Mathf.CeilToInt(_gm.RemainingPhaseTime);
        if (sec != _lastSecond && _mode != BoardMode.Tally)
        {
            _ribbon.text = (_mode == BoardMode.Discussion ? "會議討論　" : "投票　") + HudClock.Format(sec);
            bool urgent = sec <= 10 && sec > 0;
            _ribbon.color = urgent && (sec & 1) == 0 ? UiTheme.Hex("ffb08a") : UiTheme.Ribbon;
            // 展開時由會議桌負責倒數音效；收起時交給時鐘
            if (urgent && _lastSecond > 0 && !_collapsed) Sfx.Play(sec <= 5 ? "tick_urgent" : "tick", 0.7f);
            _lastSecond = sec;
        }
        foreach (Card c in _cards) Animate(c);
    }

    private void Animate(Card c)
    {
        bool talking = c.Data.IsAlive && Time.unscaledTime < c.TalkUntil;
        c.Talk.gameObject.SetActive(talking);
        if (c.Data.IsAlive) c.Figure.Play(talking ? "talk_down" : "idle_down");
        c.Voice.gameObject.SetActive(_gm.IsMicVisible(c.Data));
        string icon = _gm.IsReconnecting(c.Data.ActorNumber) ? "wifi_off" : _mode == BoardMode.Discussion && c.Data.IsAlive && _gm.HasSkipVote(c.Data.SlotIndex) ? "check" : null;
        if (icon != c.StatusIcon || c.Status.enabled != (icon != null))
        {
            c.StatusIcon = icon;
            c.Status.enabled = icon != null;
            if (icon != null) c.Status.sprite = WhArt.Icon(icon);
            // 同意提前投票的勾記放右下，避開說話泡泡；斷線圖示放右上
            UiKit.At(c.Status, icon == "check" ? Anchor.BottomRight : Anchor.TopRight, -3f, icon == "check" ? 3f : -2f, 16f, 16f);
        }
        if (c.SealAt > 0f)
        {
            // 封蠟落下：由上方 10 px 處落定，並帶一次亮起
            float t = (Time.unscaledTime - c.SealAt) / 0.14f;
            RectTransform rt = (RectTransform)c.Seal.transform;
            rt.anchoredPosition = new Vector2(-2f, 2f + Mathf.Round(10f * (1f - Mathf.Clamp01(t * t))));
            c.Seal.color = new Color(1f, 1f, 1f, Mathf.Clamp01(t * 1.5f));
            if (t >= 1f) c.SealAt = -1f;
        }
    }

    // ---------- 開票 ----------

    /// <summary>逐票開票：投票者頭像從自己的卡片飛向目標，全部落定後公布結果。</summary>
    public IEnumerator PlayVoteResultAnimation(Dictionary<int, int> votes, VoteResolution res)
    {
        _mode = BoardMode.Tally;
        _pick = Nobody;
        if (_collapsed || !_board.gameObject.activeSelf)
        {
            _collapsed = false;
            _expand.gameObject.SetActive(false);
            _root.gameObject.SetActive(true);
            PanelMotion.Open(_board, 0f, -14f, 0.18f);
        }
        foreach (Card c in _cards) c.Seal.gameObject.SetActive(false);
        RefreshControls();
        _ribbon.text = "開票";
        _ribbon.color = UiTheme.Ribbon;
        Sfx.Play("reveal_drum", 0.55f);
        yield return new WaitForSecondsRealtime(0.55f);

        List<int> order = new List<int>(votes.Keys);
        order.Sort((a, b) => (votes[a] < 0 ? 0 : 1) != (votes[b] < 0 ? 0 : 1) ? (votes[a] < 0 ? -1 : 1) : a.CompareTo(b));
        int[] landed = new int[_cards.Count];
        int skipped = 0, abstainers = 0;
        foreach (int target in votes.Values) if (target < 0 || target >= _cards.Count) abstainers++;
        float abstainStep = abstainers > 1 ? Mathf.Min(24f, (_abstainTray.rect.width - 28f) / (abstainers - 1)) : 0f;
        if (abstainers > 0) _stripText.alignment = TextAnchor.MiddleLeft;
        float pace = Mathf.Lerp(0.34f, 0.2f, order.Count / 9f);
        foreach (int voter in order)
        {
            if (voter < 0 || voter >= _cards.Count) continue;
            int target = votes[voter];
            if (target < 0 || target >= _cards.Count)
            {
                float seat = Mathf.Round(skipped * abstainStep);
                skipped++;
                yield return Fly(voter, _abstainTray, new Vector2(seat + 14f, 14f), seat);
                _stripText.text = "棄票 " + skipped + " 票";
            }
            else
            {
                int count = res.VoteCountsBySlot != null && target < res.VoteCountsBySlot.Length ? Mathf.Max(1, res.VoteCountsBySlot[target]) : 1;
                float step = count > 1 ? Mathf.Min(15f, (CardW - 12f - 28f) / (count - 1)) : 0f;
                float x = Mathf.Round(landed[target] * step);
                landed[target]++;
                yield return Fly(voter, _cards[target].Tray, new Vector2(x + 14f, 14f), x);
                _cards[target].Tally.text = landed[target].ToString();
            }
            Sfx.Play("vote_stamp", 0.7f, 0.92f + 0.03f * landed.Length);
            yield return new WaitForSecondsRealtime(pace * 0.45f);
        }
        if (abstainers == 0) _stripText.text = "開票完成，無人棄票";
        yield return new WaitForSecondsRealtime(0.45f);

        PlayerSlotData exiled = res.HasExiled ? _gm.GetPlayerDataBySlot(res.ExiledSlotIndex) : null;
        foreach (Card c in _cards)
        {
            bool chosen = exiled != null && c.Data == exiled;
            c.Tile.Picked = chosen;
            c.Name.color = chosen ? UiTheme.InkText : c.Name.color;
            if (!chosen && exiled != null && c.Data.IsAlive) c.Figure.Tint = new Color(0.55f, 0.52f, 0.62f, 1f);
        }
        Sfx.Play("vote_reveal", 0.95f);
        if (exiled != null)
        {
            ScreenFx.Flash(UiTheme.WithAlpha(UiTheme.Danger, 0.45f), 0.3f);
            _verdict.Play("snow", UiKit.Ellipsis(UiKit.Plain(exiled.NickName), 260, UiTheme.Title) + " 遭到放逐", "以 " + res.MaxVotes + " 票決議，將被逐出山莊大門", UiTheme.Danger, true, 1.9f);
        }
        else
        {
            _verdict.Play("tie", res.IsTie ? "票數平手" : "無人得票", "今晚沒有人被放逐", UiTheme.Gold, false, 1.9f);
        }
    }

    /// <summary>投票者的頭像從自己的卡片飛到目標托盤（或棄票列），落定後留在那裡。</summary>
    private IEnumerator Fly(int voter, RectTransform tray, Vector2 local, float x)
    {
        Image head = UiKit.Img(_board, WhArt.Head(_cards[voter].Data.SkinId), "Vote_" + voter);
        RectTransform rt = UiKit.At((RectTransform)head.transform, Anchor.BottomLeft, 0f, 0f, 28f, 28f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        Vector2 from = _board.InverseTransformPoint(_cards[voter].Tile.transform.TransformPoint(((RectTransform)_cards[voter].Tile.transform).rect.center));
        Vector2 to = _board.InverseTransformPoint(tray.TransformPoint(tray.rect.min + local));
        Vector2 origin = _board.rect.min;
        Sfx.Play("tick", 0.5f, 1.1f);
        const float seconds = 0.2f;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            float k = UiTheme.EaseInOut(t / seconds);
            Vector2 p = Vector2.Lerp(from, to, k) + new Vector2(0f, Mathf.Sin(k * Mathf.PI) * 14f);
            rt.anchoredPosition = new Vector2(Mathf.Round(p.x - origin.x), Mathf.Round(p.y - origin.y));
            yield return null;
        }
        Destroy(head.gameObject);
        Image stay = UiKit.Img(tray, WhArt.Head(_cards[voter].Data.SkinId), "Head_" + voter);
        UiKit.At(stay, Anchor.BottomLeft, x, 0f, 28f, 28f);
    }
}
