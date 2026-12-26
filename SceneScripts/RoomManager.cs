using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 等候廳：所有旅人以自己的角色站在壁爐前，加入、離開、更換外觀與聊天都直接發生在場景裡。
/// - 名字與角色一律由玩家資料綁定（ActorNumber），改名、換房主、重新連線都會立即更新。
/// - 房主按下開始後先通知所有人進入載入畫面，再切換場景，任何人都不會看到突兀的跳轉。
/// </summary>
public class RoomManager : UiScreen, IInRoomCallbacks, IMatchmakingCallbacks
{
    private const string ChatProp = "chatRoom";

    /// <summary>站位（背景美術座標）：房主在前排正中，依序往兩側與後排。</summary>
    private const float FrontRow = 298f;
    /// <summary>站位依進房順序由中央往外排；右後方留空，那裡在窄視窗會被對局設定面板擋住。</summary>
    private static readonly Vector2[] Spots =
    {
        new Vector2(400f, 298f), new Vector2(340f, 264f), new Vector2(460f, 264f),
        new Vector2(280f, 298f), new Vector2(520f, 298f), new Vector2(220f, 281f),
        new Vector2(580f, 281f), new Vector2(400f, 230f), new Vector2(280f, 230f)
    };

    private sealed class Guest
    {
        public int Actor;
        public string Name;
        public UiCharacter Body;
        public NameTag Tag;
        public SpeechBubble Bubble;
        public Image Mic;
        public Vector2 Pos;
        public Vector2 Target;
        public bool Leaving;
        public bool Offline;
        public float EmoteAt;
    }

    private static readonly Color OfflineTint = new Color(0.60f, 0.60f, 0.78f, 0.55f);
    private readonly List<Guest> _guests = new List<Guest>();
    private readonly List<SpeechBubble> _talking = new List<SpeechBubble>();
    private int _boundActor = -1;
    private PixelButton _leave;
    private RectTransform _root;
    private RectTransform _plaque;
    private Text _roomName;
    private Text _count;
    private RectTransform _status;
    private Text _statusText;
    private RoomSettingsUI _settings;
    private ChatBox _chat;
    private RectTransform _chatPanel;
    private RectTransform _actions;
    private PixelButton _start;
    private PixelButton _mic;
    private MicrophoneManager _voice;
    private bool _starting;

    // ---------- 生命週期 ----------

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            SceneFlow.Load(PhotonNetwork.IsConnected ? SceneFlow.Lobby : SceneFlow.Title);
            return;
        }
        EscapeStack.Clear();
        ToastLayer.TopOffset = 36;
        MenuBackdrop.Set(BackdropMode.Lounge);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayLobbyMusic();
        _voice = FindObjectOfType<MicrophoneManager>();
        Build();
        EnterRoom(true);
        SceneFlow.Ready();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        PhotonNetwork.AddCallbackTarget(this);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        SkinPicker.CloseIfOpen();
        foreach (Guest g in _guests)
        {
            if (g.Body != null) Destroy(g.Body.gameObject);
            if (g.Tag != null) Destroy(g.Tag.gameObject);
            if (g.Bubble != null) Destroy(g.Bubble.gameObject);
        }
    }

    /// <summary>進入房間（初次進入、對局結束返回、重新連線後）時的共同初始化。</summary>
    private void EnterRoom(bool instant)
    {
        _boundActor = PhotonNetwork.LocalPlayer.ActorNumber;
        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable
        {
            { RoomPropKeys.PlayerScene, SceneFlow.Room },
            { RoomPropKeys.PlayerMic, false }
        });
        if (PhotonNetwork.IsMasterClient) ReopenRoom();
        PlayerNames.EnsureUnique();
        PlayerSkins.EnsureUnique();
        if (_voice != null) _voice.EnterWaitingRoom();
        UpdatePlayerList(instant);
    }

    private static void ReopenRoom()
    {
        Room room = PhotonNetwork.CurrentRoom;
        room.PlayerTtl = ConnectionGuard.RoomPlayerTtl;
        room.EmptyRoomTtl = ConnectionGuard.RoomPlayerTtl;
        room.IsOpen = true;
        room.IsVisible = true;
        object flow;
        if (room.CustomProperties.TryGetValue(RoomPropKeys.Flow, out flow) && !string.IsNullOrEmpty(flow as string))
        {
            room.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomPropKeys.Flow, string.Empty } });
        }
    }

    // ---------- 建置 ----------

    private void Build()
    {
        _root = NewRoot(UiLayer.Hud, "Room");

        Image plaque = UiKit.Panel(_root, "plaque", "RoomName");
        _plaque = (RectTransform)plaque.transform;
        UiKit.At(UiKit.Icon(_plaque, "home"), Anchor.Left, 13f, 1f, 16f, 16f);
        _roomName = UiKit.Label(_plaque, string.Empty, UiTheme.Ribbon, TextAnchor.MiddleLeft);
        _roomName.horizontalOverflow = HorizontalWrapMode.Overflow;
        _count = UiKit.Label(_plaque, string.Empty, UiTheme.Gold, TextAnchor.MiddleRight);

        Image status = UiKit.Panel(_root, "panel_hud", "Status", false);
        _status = (RectTransform)status.transform;
        _statusText = UiKit.Label(_status, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft);
        _statusText.horizontalOverflow = HorizontalWrapMode.Overflow;

        _settings = gameObject.AddComponent<RoomSettingsUI>();
        _settings.Build(_root);

        Image chat = UiKit.Panel(_root, "panel_hud", "ChatPanel");
        _chatPanel = (RectTransform)chat.transform;
        _chat = UiKit.Fill(ChatBox.Create(_chatPanel, "RoomChat", "說點什麼（Enter 送出）", 120), 6f, 6f, 6f, 6f);
        _chat.OnSend = SendChat;
        _chat.EmptyHint = "和其他旅人打聲招呼吧。";

        _actions = UiKit.Node(_root, "Actions");
        _start = UiKit.Button(_actions, ButtonStyle.Primary, "開始遊戲", "door_open", OnClickStartGame, "Btn_StartGame");
        _start.ClickSound = "ui_confirm";
        UiKit.At(_start, Anchor.BottomRight, 0f, 0f, 142f, 32f);
        _leave = UiKit.Button(_actions, ButtonStyle.Secondary, "離開", "exit", OnClickLeftRoom, "Btn_LeaveRoom");
        _leave.ClickSound = "ui_back";

        PixelButton gear = UiKit.IconButton(_actions, "gear", "設定（Esc）", Settings.Open);
        PixelButton help = UiKit.IconButton(_actions, "help", "山莊指南", GuidePanel.Open);
        PixelButton skin = UiKit.IconButton(_actions, "people", "更換外觀", SkinPicker.Toggle);
        skin.name = "Btn_Skin";
        _mic = UiKit.IconButton(_actions, "mic_off", "麥克風（V）", ToggleMic);
        _mic.name = "Btn_Mic";
        PixelButton[] row = { gear, help, skin, _mic };
        for (int i = 0; i < row.Length; i++) UiKit.At(row[i], Anchor.BottomRight, -i * 30f, 38f, 28f, 28f);
        Layout();
    }

    protected override void Layout()
    {
        if (_root == null) return;
        Vector2Int size = UiRoot.Size;
        UiKit.At(_plaque, Anchor.TopLeft, UiTheme.Pad, -7f, _plaque.sizeDelta.x, 24f);
        UiKit.At(_status, Anchor.TopLeft, 10f, -34f, _status.sizeDelta.x, 24f);
        UiKit.At(_settings.Panel, Anchor.TopRight, -UiTheme.Pad, -7f, 200f, 138f);
        UiKit.At(_actions, Anchor.BottomRight, -10f, 9f, 236f, 70f);
        float chat = Mathf.Clamp(size.y - 280f, 82f, 130f);
        UiKit.At(_chatPanel, Anchor.BottomLeft, UiTheme.Pad, UiTheme.Pad, Mathf.Min(260f, size.x - 268f), chat);
        // 最前排旅人的名牌要露在聊天框上方
        if (MenuBackdrop.Mode == BackdropMode.Lounge) MenuBackdrop.KeepAbove(FrontRow, UiTheme.Pad + chat + 10f * MenuBackdrop.PixelRatio + 10f);
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null || _root == null) return;
        UiKit.FitName(_roomName, room.Name, 150, _plaque);
        int w = UiKit.TextWidth(_roomName.text);
        _count.text = room.PlayerCount + " / " + room.MaxPlayers;
        _plaque.sizeDelta = new Vector2((w + 96) & ~1, 24f);
        UiKit.At(_roomName, Anchor.Left, 33f, 1f, w + 4f, 16f);
        UiKit.At(_count, Anchor.Right, -14f, 1f, 40f, 16f);

        bool host = PhotonNetwork.IsMasterClient;
        bool waiting = System.Array.Exists(PhotonNetwork.PlayerList, p => p.IsInactive);
        string text = waiting ? "有旅人正在重新連線…"
            : host ? room.PlayerCount >= GameConfig.MaxPlayers ? "人數到齊，可以開始九人正式局。" : "人數不足九人時，職業會自動縮放。"
            : "等待房主開始遊戲…";
        _statusText.text = text;
        _status.sizeDelta = new Vector2((UiKit.TextWidth(text) + 17) & ~1, 24f);
        UiKit.Fill(_statusText, 8f, 0f, 6f, 0f);
        _start.gameObject.SetActive(host);
        _start.interactable = !_starting;
        UiKit.At(_leave, Anchor.BottomRight, host ? -148f : 0f, 0f, host ? 84f : 118f, 28f);
        _settings.RefreshUI();
    }

    // ---------- 旅人 ----------

    public void UpdatePlayerList()
    {
        UpdatePlayerList(false);
    }

    private void UpdatePlayerList(bool instant)
    {
        if (_root == null || PhotonNetwork.CurrentRoom == null || MenuBackdrop.Mode != BackdropMode.Lounge) return;
        // 斷線中的旅人仍保留席位，因此留在原地並標示離線
        List<Player> players = new List<Player>(PhotonNetwork.PlayerList);
        // 房主站在正中，其餘依進房順序
        players.Sort((a, b) => a.IsMasterClient != b.IsMasterClient ? (a.IsMasterClient ? -1 : 1) : a.ActorNumber.CompareTo(b.ActorNumber));

        foreach (Guest g in _guests)
        {
            if (!g.Leaving && !players.Exists(p => p.ActorNumber == g.Actor)) SendAway(g);
        }
        for (int i = 0; i < players.Count && i < Spots.Length; i++)
        {
            Player p = players[i];
            Guest g = _guests.Find(x => x.Actor == p.ActorNumber && !x.Leaving);
            bool fresh = g == null;
            int skin = PlayerSkins.Of(p);
            if (fresh)
            {
                g = CreateGuest(p.ActorNumber, skin > 0 ? skin : 1);
                g.Pos = instant ? Spots[i] : new Vector2(MenuBackdrop.VisibleArea.xMin - 20f, 280f);
                if (instant) g.Body.PlayOnce("spawn_down", "idle_down");
            }
            else if (skin > 0 && g.Body.Skin != skin)
            {
                g.Body.SetSkin(skin);
                Puff(g.Pos);
            }
            g.Target = Spots[i];
            g.Body.gameObject.SetActive(skin > 0 || !fresh);
            g.Name = PlayerNames.Of(p);
            g.Offline = p.IsInactive;
            g.Body.Body.color = g.Offline ? OfflineTint : Color.white;
            g.Tag.Set(g.Name, g.Offline ? "wifi_off" : p.IsMasterClient ? "crown" : null, p.IsLocal, p.IsLocal ? UiTheme.Gold : g.Offline ? UiTheme.PaperDim : UiTheme.PaperBright);
            object mic;
            g.Mic.enabled = !g.Offline && p.CustomProperties.TryGetValue(RoomPropKeys.PlayerMic, out mic) && mic is bool && (bool)mic;
        }
        RefreshHeader();
        SkinPicker.Refresh();
    }

    private Guest CreateGuest(int actor, int skin)
    {
        Guest g = new Guest { Actor = actor, EmoteAt = Time.unscaledTime + Random.Range(5f, 12f) };
        g.Body = UiCharacter.Create(MenuBackdrop.Stage, skin, "Guest_" + actor);
        g.Tag = NameTag.Create(MenuBackdrop.Stage, "Tag_" + actor);
        g.Mic = UiKit.Icon(g.Tag.transform, "mic");
        UiKit.At(g.Mic, Anchor.Right, 17f, 0f, 16f, 16f);
        g.Mic.enabled = false;
        g.Bubble = SpeechBubble.Create(MenuBackdrop.Stage);
        _guests.Add(g);
        return g;
    }

    private void SendAway(Guest g)
    {
        g.Leaving = true;
        g.Offline = false;
        g.Body.Body.color = Color.white;
        g.Tag.Set(g.Name, null, false, UiTheme.PaperDim);
        g.Target = new Vector2(MenuBackdrop.VisibleArea.xMin - 30f, 284f);
        g.Bubble.gameObject.SetActive(false);
        g.Mic.enabled = false;
    }

    private static void Puff(Vector2 at)
    {
        if (MenuBackdrop.Stage == null) return;
        UiPuff.Create(MenuBackdrop.Stage, at.x, at.y - 24f);
    }

    private void Update()
    {
        UpdateGuests();
        if (_mic != null && _voice != null)
        {
            _mic.interactable = _voice.CanTransmitNow;
            _mic.SetIcon(_voice.isMicrophoneEnabled ? "mic" : "mic_off");
            _mic.Picked = _voice.isMicrophoneEnabled;
        }
        if (_starting) LoadingScreen.SetProgress(0.03f + 0.17f * PhotonNetwork.LevelLoadingProgress, "正在鎖上大門");
        if (!LoadingScreen.Visible && Input.GetKeyDown(KeyCode.Return) && !GameInput.Typing && !_chat.JustSubmitted && !EscapeStack.Any) _chat.Focus();
    }

    /// <summary>站在邊緣的旅人名字太長時，名牌往內移，不超出畫面。</summary>
    private static float TagShift(Guest g, Rect area, float scale)
    {
        if (g.Leaving) return 0f;
        float half = g.Tag.Width * 0.5f * scale + 3f;
        return Mathf.Clamp(g.Target.x, area.xMin + half, area.xMax - half) - g.Target.x;
    }

    private void UpdateGuests()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        // 名牌與泡泡維持介面的像素倍率，不跟著背景放大
        float k = 1f / MenuBackdrop.PixelRatio;
        Vector3 plateScale = new Vector3(k, k, 1f);
        Rect area = MenuBackdrop.VisibleArea;
        for (int i = _guests.Count - 1; i >= 0; i--)
        {
            Guest g = _guests[i];
            if (g.Body == null)
            {
                _guests.RemoveAt(i);
                continue;
            }
            Vector2 delta = g.Target - g.Pos;
            bool walking = delta.sqrMagnitude > 1f;
            if (walking)
            {
                g.Pos = Vector2.MoveTowards(g.Pos, g.Target, 92f * dt);
                bool side = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) * 0.8f;
                g.Body.Play(side ? "walk_right" : delta.y > 0f ? "walk_down" : "walk_up");
                g.Body.Flip(side && delta.x < 0f);
            }
            else if (g.Leaving)
            {
                Destroy(g.Body.gameObject);
                Destroy(g.Tag.gameObject);
                Destroy(g.Bubble.gameObject);
                _guests.RemoveAt(i);
                continue;
            }
            else
            {
                g.Pos = g.Target;
                g.Body.Flip(false);
                bool talking = g.Bubble.Showing || g.Mic.enabled;
                if (talking) g.Body.Play("talk_down");
                else if (g.Body.Current != "spawn_down") g.Body.Play("idle_down");
            }
            MenuBackdrop.Place(g.Body, g.Pos.x, g.Pos.y);
            MenuBackdrop.Place(g.Tag, g.Pos.x + TagShift(g, area, k), g.Pos.y + 10f);
            MenuBackdrop.Place(g.Bubble, g.Pos.x, g.Pos.y - 58f);
            g.Tag.transform.localScale = g.Bubble.transform.localScale = plateScale;
        }
        SortGuests();
        _talking.Clear();
        foreach (Guest g in _guests)
        {
            if (!g.Bubble.Showing || g.Leaving) continue;
            g.Bubble.Anchor = MenuBackdrop.ToUi(new Vector2(g.Pos.x, g.Pos.y - 58f));
            _talking.Add(g.Bubble);
        }
        if (_talking.Count == 0) return;
        Vector2Int size = UiRoot.Size;
        Vector2 panel = _settings.Panel.sizeDelta;
        SpeechBubble.Spread(_talking, 4f, size.x - 4f, new Rect(size.x - 8f - panel.x, size.y - 7f - panel.y, panel.x, panel.y));
    }

    /// <summary>越靠近鏡頭（y 越大）越晚繪製；名牌與對話泡泡永遠在所有角色之上。</summary>
    private void SortGuests()
    {
        bool sorted = true;
        for (int i = 1; i < _guests.Count; i++)
        {
            if (_guests[i - 1].Pos.y > _guests[i].Pos.y + 0.01f) sorted = false;
        }
        if (sorted && _guests.Count > 0 && _guests[_guests.Count - 1].Bubble.transform.GetSiblingIndex() == MenuBackdrop.Stage.childCount - 1) return;
        _guests.Sort((a, b) => a.Pos.y.CompareTo(b.Pos.y));
        foreach (Guest g in _guests) g.Body.transform.SetAsLastSibling();
        foreach (Guest g in _guests) g.Tag.transform.SetAsLastSibling();
        foreach (Guest g in _guests) g.Bubble.transform.SetAsLastSibling();
    }

    // ---------- 聊天與語音 ----------

    private static void SendChat(string message)
    {
        message = message.Trim();
        if (message.Length == 0 || !PhotonNetwork.InRoom) return;
        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable
        {
            { ChatProp, PhotonNetwork.ServerTimestamp + "|" + message }
        });
    }

    private void ReceiveChat(Player sender, string raw)
    {
        if (string.IsNullOrEmpty(raw)) return;
        int sep = raw.IndexOf('|');
        string text = sep >= 0 ? raw.Substring(sep + 1) : raw;
        _chat.AddMessage(PlayerNames.Of(sender), text, sender.IsLocal ? UiTheme.Gold : UiTheme.Ice);
        Guest g = _guests.Find(x => x.Actor == sender.ActorNumber);
        if (g != null) g.Bubble.Say(text);
        if (!sender.IsLocal) Sfx.Play("ui_toast", 0.35f);
    }

    private void ToggleMic()
    {
        if (_voice != null) _voice.ToggleCurrentChannelMicrophone();
    }

    // ---------- 開始與離開 ----------

    public void OnClickStartGame()
    {
        if (!PhotonNetwork.IsMasterClient || _starting) return;
        _starting = true;
        _start.interactable = false;
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomPropKeys.Flow, RoomPropKeys.FlowStart } });
        StartCoroutine(StartMatch());
    }

    private IEnumerator StartMatch()
    {
        ShowDeparture();
        yield return new WaitForSecondsRealtime(0.7f);
        if (PhotonNetwork.InRoom) PhotonNetwork.LoadLevel(SceneFlow.Match);
    }

    private void ShowDeparture()
    {
        _starting = true;
        SkinPicker.CloseIfOpen();
        LoadingScreen.Show("夜幕低垂", "旅人們正在集合", true);
        List<Traveller> list = new List<Traveller>();
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (!p.IsInactive) list.Add(new Traveller { Skin = Mathf.Max(1, PlayerSkins.Of(p)) });
        }
        LoadingScreen.SetTravellers(list);
        Sfx.Play("bell_meeting", 0.5f);
    }

    public void OnClickLeftRoom()
    {
        ConnectionGuard.LeaveRoom();
    }

    // ---------- Photon 回呼 ----------

    public void OnPlayerEnteredRoom(Player player)
    {
        UpdatePlayerList(false);
        _chat.AddNotice(UiKit.Plain(PlayerNames.Of(player)) + (player.HasRejoined ? " 重新連線了。" : " 走進了山莊。"), UiTheme.Good);
        Sfx.Play("player_join", 0.7f);
    }

    public void OnPlayerLeftRoom(Player player)
    {
        UpdatePlayerList(false);
        if (player.IsInactive)
        {
            _chat.AddNotice(UiKit.Plain(PlayerNames.Of(player)) + " 失去連線，席位保留 " + ConnectionGuard.RoomPlayerTtl / 1000 + " 秒。", UiTheme.Amber);
            Sfx.Play("player_leave", 0.6f);
            return;
        }
        _chat.AddNotice(UiKit.Plain(PlayerNames.Of(player)) + " 離開了山莊。", UiTheme.PaperDim);
        Sfx.Play("player_leave", 0.6f);
        PlayerSkins.EnsureUnique();
    }

    public void OnRoomPropertiesUpdate(ExitGames.Client.Photon.Hashtable changed)
    {
        if (changed.ContainsKey(RoomPropKeys.Flow) && (changed[RoomPropKeys.Flow] as string) == RoomPropKeys.FlowStart && !_starting) ShowDeparture();
        RefreshHeader();
    }

    public void OnPlayerPropertiesUpdate(Player target, ExitGames.Client.Photon.Hashtable changed)
    {
        if (changed == null) return;
        if (changed.ContainsKey(ChatProp)) ReceiveChat(target, changed[ChatProp] as string);
        if (changed.ContainsKey(PlayerSkins.PropKey)) PlayerSkins.EnsureUnique();
        // 只有聊天內容改變時不需要重排；暱稱（ActorProperties.PlayerName）、外觀與麥克風都會更新名牌
        if (changed.Count > 1 || !changed.ContainsKey(ChatProp)) UpdatePlayerList(false);
    }

    public void OnMasterClientSwitched(Player newMaster)
    {
        if (!PhotonNetwork.InRoom) return; // 自己正在離開
        if (PhotonNetwork.IsMasterClient && !_starting) ReopenRoom();
        UpdatePlayerList(false);
        _chat.AddNotice(UiKit.Plain(PlayerNames.Of(newMaster)) + " 成為新的房主。", UiTheme.Gold);
        // 房主在按下開始後離線：由新房主接手完成切換
        if (PhotonNetwork.IsMasterClient && _starting) StartCoroutine(StartMatch());
    }

    public void OnJoinedRoom()
    {
        // 初次加入時 PUN 會先載入場景才送出這個通知，此時 Start 已完成綁定；
        // 重新連線則可能換了新的編號、名單也可能在離線期間改變，因此只對照差異，不重建所有人
        if (_boundActor == PhotonNetwork.LocalPlayer.ActorNumber) UpdatePlayerList(false);
        else EnterRoom(false);
    }

    public void OnFriendListUpdate(List<FriendInfo> friendList) { }
    public void OnCreatedRoom() { }
    public void OnCreateRoomFailed(short returnCode, string message) { }
    public void OnJoinRoomFailed(short returnCode, string message) { }
    public void OnJoinRandomFailed(short returnCode, string message) { }
    public void OnLeftRoom() { }
}
