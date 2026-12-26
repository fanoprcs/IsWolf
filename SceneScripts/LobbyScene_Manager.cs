using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 大廳＝山莊的登記簿：左頁填寫暱稱與外觀，右頁列出今晚開放的山莊並可建立新的一間。
/// - 房間清單以增量更新維護完整快取，不會因為只收到差異而讓其他房間消失。
/// - 暱稱即時驗證並記住上次使用的名字；空清單、連線中、加入失敗都有對應的狀態說明。
/// </summary>
public class LobbyScene_Manager : UiScreen, ILobbyCallbacks, IConnectionCallbacks, IMatchmakingCallbacks
{
    public const int MaxNameLength = 8;
    public const int MaxRoomNameLength = 16;
    private const string PrefName = "wh_nickname";
    private const int RowHeight = 30;

    private readonly Dictionary<string, RoomInfo> _rooms = new Dictionary<string, RoomInfo>();
    private readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>();

    private sealed class Row
    {
        public PixelButton Button;
        public Text Name;
        public Text Count;
        public Image People;
    }

    private RectTransform _root;
    private RectTransform _left;
    private RectTransform _right;
    private RectTransform _spineLeft;
    private RectTransform _spineRight;
    private RectTransform _mark;
    private InputField _nameInput;
    private Text _nameHint;
    private Image _nameState;
    private UiCharacter _avatar;
    private Text _skinLabel;
    private InputField _roomInput;
    private ScrollRect _list;
    private Text _listTitle;
    private RectTransform _empty;
    private Text _emptyText;
    private PixelButton _join;
    private PixelButton _create;
    private string _selected = string.Empty;
    private int _skin;
    private bool _busy;
    private bool _inLobby;
    private float _busyUntil;

    // ---------- 建置 ----------

    private void Start()
    {
        if (!PhotonNetwork.IsConnected)
        {
            SceneFlow.Load(SceneFlow.Title);
            return;
        }
        EscapeStack.Clear();
        ToastLayer.TopOffset = 8;
        PhotonNetwork.AutomaticallySyncScene = true;
        MenuBackdrop.Set(BackdropMode.Desk);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayLobbyMusic();
        // 前一局的狀態不帶進新的房間
        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomPropKeys.PlayerScene, SceneFlow.Lobby } });

        Build();
        if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InLobby) PhotonNetwork.JoinLobby();
        _inLobby = PhotonNetwork.InLobby;
        RebuildList();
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

    private void Build()
    {
        _root = NewRoot(UiLayer.Hud, "Lobby");
        Image spineL = UiKit.Img(_root, WhArt.Ui("book_l"), "PageLeft", true);
        Image spineR = UiKit.Img(_root, WhArt.Ui("book_r"), "PageRight", true);
        spineL.type = spineR.type = Image.Type.Tiled;
        _spineLeft = (RectTransform)spineL.transform;
        _spineRight = (RectTransform)spineR.transform;
        _mark = (RectTransform)UiKit.Img(_root, WhArt.Ui("bookmark"), "Bookmark").transform;
        _left = UiKit.Node(_spineLeft, "Left");
        _right = UiKit.Node(_spineRight, "Right");

        BuildGuestPage();
        BuildRoomPage();
        Layout();
        PanelMotion.Open(_root, 0f, -12f, 0.24f);
    }

    private static void PageTitle(RectTransform page, string icon, string text, out Text label)
    {
        UiKit.At(UiKit.Icon(page, icon), Anchor.TopLeft, 0f, 0f, 16f, 16f);
        label = UiKit.Label(page, text, UiTheme.InkTitle, TextAnchor.MiddleLeft);
        UiKit.At(label, Anchor.TopLeft, 22f, 0f, 190f, 16f);
        UiKit.TopBar(UiKit.Img(page, WhArt.Ui("rule_paper"), "Rule"), 0f, 0f, -20f, 2f);
    }

    private void BuildGuestPage()
    {
        Text title;
        PageTitle(_left, "edit", "旅客登記", out title);

        // 外觀
        Image frame = UiKit.Panel(_left, "paper_inset", "Portrait", false);
        UiKit.At(frame, Anchor.Top, 0f, -30f, 96f, 88f);
        _avatar = UiCharacter.Create(frame.transform, PlayerSkins.Preferred, "Avatar");
        UiKit.At(_avatar, Anchor.Bottom, 0f, 13f, 0f, 0f);
        PixelButton prev = UiKit.IconButton(_left, "left", "上一個外觀", () => StepSkin(-1), ButtonStyle.Paper);
        prev.name = "Btn_SkinPrev";
        UiKit.At(prev, Anchor.Top, -66f, -60f, 24f, 26f);
        PixelButton next = UiKit.IconButton(_left, "right", "下一個外觀", () => StepSkin(1), ButtonStyle.Paper);
        next.name = "Btn_SkinNext";
        UiKit.At(next, Anchor.Top, 66f, -60f, 24f, 26f);
        _skinLabel = UiKit.Label(_left, string.Empty, UiTheme.InkSoft, TextAnchor.MiddleCenter);
        UiKit.At(_skinLabel, Anchor.Top, 0f, -120f, 160f, 16f);
        _skin = PlayerSkins.Preferred;
        _skinLabel.text = "外觀 " + _skin + " / " + WhArt.SkinCount;

        // 暱稱
        UiKit.At(UiKit.Label(_left, "旅客姓名", UiTheme.InkText, TextAnchor.MiddleLeft), Anchor.TopLeft, 0f, -140f, 120f, 16f);
        _nameInput = UiKit.Input(_left, "最多 8 個字", MaxNameLength, "Input_Name", _ => CommitName(true));
        UiKit.TopBar(_nameInput, 0f, 0f, -158f, 24f);
        _nameInput.text = InitialName();
        _nameInput.onValueChanged.AddListener(_ => CommitName(false));
        _nameState = UiKit.Icon(_nameInput.transform, "check", "State");
        UiKit.At(_nameState, Anchor.Right, -5f, 0f, 16f, 16f);
        _nameHint = UiKit.Label(_left, string.Empty, UiTheme.InkSoft, TextAnchor.UpperLeft);
        UiKit.TopBar(_nameHint, 1f, 0f, -186f, 32f);
        CommitName(false);

        PixelButton back = UiKit.Button(_left, ButtonStyle.Paper, "回主選單", "left", BacktoStartScene, "Btn_BackToTitle");
        back.ClickSound = "ui_back";
        UiKit.At(back, Anchor.BottomLeft, 0f, 0f, 104f, 26f);
    }

    private void BuildRoomPage()
    {
        PageTitle(_right, "home", "今晚開放的山莊", out _listTitle);
        _list = UiKit.Scroll(_right, "RoomList");

        _empty = UiKit.Node(_right, "Empty");
        UiKit.At(UiKit.Icon(_empty, "moon"), Anchor.Center, 0f, 26f, 16f, 16f);
        _emptyText = UiKit.Label(_empty, string.Empty, UiTheme.InkSoft, TextAnchor.UpperCenter);
        UiKit.At(_emptyText, Anchor.Center, 0f, -6f, 220f, 40f);

        _join = UiKit.Button(_right, ButtonStyle.Primary, "入住所選山莊", "door_open", OnClickJoinRoom, "Btn_Join");
        _join.ClickSound = "ui_confirm";
        _roomInput = UiKit.Input(_right, "山莊名稱（選填）", MaxRoomNameLength, "Input_Room", _ => OnClickCreateRoom());
        _create = UiKit.Button(_right, ButtonStyle.Teal, "建立", "plus", OnClickCreateRoom, "Btn_Create");
        _create.ClickSound = "ui_confirm";
    }

    protected override void Layout()
    {
        if (_root == null) return;
        Vector2Int size = UiRoot.Size;
        float w = Mathf.Min(size.x - 20f, 600f);
        float h = Mathf.Min(size.y - 24f, 316f);
        float half = Mathf.Floor(w * 0.5f);
        UiKit.At(_spineLeft, Anchor.Center, -Mathf.Floor(half * 0.5f), 0f, half, h);
        UiKit.At(_spineRight, Anchor.Center, half - Mathf.Floor(half * 0.5f), 0f, half, h);
        UiKit.At(_mark, Anchor.Center, half - 42f, h * 0.5f - 15f, 11f, 34f);
        UiKit.Fill(_left, 24f, 18f, 30f, 26f);
        UiKit.Fill(_right, 30f, 18f, 24f, 26f);

        UiKit.Fill(_list, 0f, 28f, 0f, 66f);
        UiKit.Fill(_empty, 0f, 28f, 0f, 66f);
        UiKit.BottomBar(_join, 0f, 0f, 33f, 28f);
        UiKit.BottomBar(_roomInput, 0f, 72f, 0f, 26f);
        UiKit.At(_create, Anchor.BottomRight, 0f, 0f, 68f, 26f);
        if (_rows.Count > 0) RebuildList();
    }

    // ---------- 暱稱與外觀 ----------

    private static string InitialName()
    {
        // 以玩家自己登記的名字為準：房間內為了避免重名加上的編號不帶回大廳
        string current = PlayerPrefs.GetString(PrefName, string.Empty);
        if (current.Length == 0) current = PhotonNetwork.LocalPlayer.NickName ?? string.Empty;
        if (current.Length > MaxNameLength) current = current.Substring(0, MaxNameLength);
        return string.IsNullOrEmpty(current) ? "旅人" + Random.Range(10, 99) : current;
    }

    private void StepSkin(int dir)
    {
        _skin = (_skin - 1 + dir + WhArt.SkinCount) % WhArt.SkinCount + 1;
        PlayerSkins.Preferred = _skin;
        _avatar.SetSkin(_skin);
        _avatar.PlayOnce("spawn_down", "idle_down");
        _skinLabel.text = "外觀 " + _skin + " / " + WhArt.SkinCount;
    }

    /// <summary>驗證並套用暱稱；回傳是否有效。</summary>
    private bool CommitName(bool announce)
    {
        string value = _nameInput.text.Trim();
        string problem = ValidateName(value);
        bool ok = problem == null;
        UiKit.SetSprite(_nameState, WhArt.Icon(ok ? "check" : "warning"));
        _nameHint.text = ok ? "其他旅人會看到這個名字。" : problem;
        _nameHint.color = ok ? UiTheme.InkSoft : UiTheme.InkDanger;
        _nameInput.GetComponent<InputFeel>().SetError(!ok && announce);
        if (!ok) return false;
        PhotonNetwork.LocalPlayer.NickName = value;
        PlayerPrefs.SetString(PrefName, value);
        return true;
    }

    /// <summary>暱稱規則：1–8 字，文字、數字、底線或連字號。有效時回傳 null。</summary>
    public static string ValidateName(string value)
    {
        if (string.IsNullOrEmpty(value)) return "請填寫姓名，1 到 8 個字。";
        if (value.Length > MaxNameLength) return "名字太長了，最多 8 個字。";
        return IsAllowedCharacters(value) ? null : "只能使用文字、數字、底線與連字號。";
    }

    public static bool IsAllowedCharacters(string input)
    {
        return Regex.IsMatch(input, @"^[\p{L}\p{Nd}_-]+$");
    }

    // ---------- 房間清單 ----------

    public void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        foreach (RoomInfo r in roomList)
        {
            if (r.RemovedFromList || !r.IsVisible) _rooms.Remove(r.Name);
            else _rooms[r.Name] = r;
        }
        RebuildList();
    }

    private void RebuildList()
    {
        if (_root == null) return;
        List<RoomInfo> open = new List<RoomInfo>();
        foreach (RoomInfo r in _rooms.Values)
        {
            if (r.IsOpen && r.PlayerCount > 0) open.Add(r);
        }
        open.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        // 沿用既有的列：清單更新時，正在滑過或按下的列不會被重建而吃掉點擊
        List<string> gone = new List<string>();
        foreach (string known in _rows.Keys)
        {
            if (!open.Exists(r => r.Name == known)) gone.Add(known);
        }
        foreach (string known in gone)
        {
            Destroy(_rows[known].Button.gameObject);
            _rows.Remove(known);
        }
        bool stillThere = false;
        int width = Mathf.RoundToInt(((RectTransform)_list.transform).rect.width - 96f);
        for (int i = 0; i < open.Count; i++)
        {
            RoomInfo info = open[i];
            Row row;
            if (!_rows.TryGetValue(info.Name, out row)) _rows[info.Name] = row = NewRow(info.Name);
            bool full = info.PlayerCount >= info.MaxPlayers;
            UiKit.TopBar(row.Button, 0f, 2f, -i * (RowHeight + 2f), RowHeight);
            UiKit.FitName(row.Name, info.Name, width, row.Button);
            row.Button.interactable = !full;
            row.Button.Picked = info.Name == _selected;
            row.Count.text = full ? "客滿" : info.PlayerCount + " / " + info.MaxPlayers;
            row.Count.color = full ? UiTheme.InkDanger : UiTheme.InkTitle;
            row.People.enabled = !full;
            stillThere |= info.Name == _selected && !full;
        }
        if (!stillThere) _selected = string.Empty;
        _list.content.sizeDelta = new Vector2(0f, open.Count * (RowHeight + 2f));
        _list.gameObject.SetActive(open.Count > 0);
        _empty.gameObject.SetActive(open.Count == 0);
        _emptyText.text = _inLobby ? "今晚還沒有人開門。\n不如由你點亮第一盞燈？" : "正在翻閱登記簿…";
        _listTitle.text = open.Count > 0 ? "今晚開放的山莊（" + open.Count + "）" : "今晚開放的山莊";
        RefreshButtons();
    }

    private Row NewRow(string roomName)
    {
        Row row = new Row { Button = UiKit.Tile(_list.content, "row_", () => OnClickRoom(roomName), "Room_" + roomName) };
        Transform t = row.Button.Content;
        UiKit.At(UiKit.Icon(t, "door_close"), Anchor.Left, 8f, 0f, 16f, 16f);
        row.Name = UiKit.Fill(UiKit.Label(t, string.Empty, UiTheme.InkText, TextAnchor.MiddleLeft), 28f, 0f, 62f, 0f);
        row.Count = UiKit.At(UiKit.Label(t, string.Empty, UiTheme.InkTitle, TextAnchor.MiddleRight), Anchor.Right, -8f, 0f, 44f, 16f);
        row.People = UiKit.At(UiKit.Icon(t, "people"), Anchor.Right, -42f, 0f, 16f, 16f);
        return row;
    }

    private void RefreshButtons()
    {
        if (_join == null) return;
        _join.interactable = !_busy && _selected.Length > 0;
        _create.interactable = !_busy && _inLobby;
    }

    public void OnClickRoom(string roomName)
    {
        // 連點兩下直接入住
        if (_selected == roomName && !_busy)
        {
            OnClickJoinRoom();
            return;
        }
        _selected = roomName;
        foreach (KeyValuePair<string, Row> row in _rows) row.Value.Button.Picked = row.Key == roomName;
        RefreshButtons();
    }

    // ---------- 加入與建立 ----------

    private bool BeginBusy(string message)
    {
        if (_busy || !PhotonNetwork.IsConnectedAndReady) return false;
        if (!CommitName(true))
        {
            Sfx.Play("ui_error", 0.8f);
            _nameInput.ActivateInputField();
            return false;
        }
        _busy = true;
        _busyUntil = Time.unscaledTime + 12f;
        RefreshButtons();
        LoadingScreen.Show("前往咆哮山莊", message);
        return true;
    }

    public void OnClickJoinRoom()
    {
        if (_selected.Length == 0 || !BeginBusy("正在敲開大門")) return;
        PhotonNetwork.JoinRoom(_selected);
    }

    public void OnClickCreateRoom()
    {
        if (!BeginBusy("正在點亮壁爐")) return;
        string roomName = _roomInput.text.Trim();
        if (roomName.Length == 0) roomName = "山莊房間_" + Random.Range(100, 999);
        RoomOptions options = new RoomOptions
        {
            MaxPlayers = GameConfig.MaxPlayers,
            IsOpen = true,
            IsVisible = true,
            EmptyRoomTtl = ConnectionGuard.RoomPlayerTtl,
            PlayerTtl = ConnectionGuard.RoomPlayerTtl,
            CustomRoomProperties = new ExitGames.Client.Photon.Hashtable
            {
                { RoomPropKeys.TimingPreset, (int)TimingPreset.Standard },
                { RoomPropKeys.MapLayout, (int)MapLayoutMode.Random },
                { RoomPropKeys.SoloRole, (int)Careers.wolf }
            }
        };
        PhotonNetwork.CreateRoom(roomName, options);
    }

    private void Update()
    {
        if (_busy && !PhotonNetwork.InRoom && Time.unscaledTime > _busyUntil) Failed("山莊沒有回應，請再試一次。");
    }

    private void Failed(string reason)
    {
        if (!_busy) return;
        _busy = false;
        RefreshButtons();
        LoadingScreen.Hide(Wipe.Dissolve, () => GameEventBus.RaiseToast(reason, UiTheme.Danger));
        Sfx.Play("ui_error", 0.8f);
    }

    public void OnJoinedRoom()
    {
        // 房主建立房間後進入等待廳；加入者由 PUN 自動同步場景
        if (PhotonNetwork.IsMasterClient) PhotonNetwork.LoadLevel(SceneFlow.Room);
    }

    public void OnCreateRoomFailed(short returnCode, string message)
    {
        Failed(returnCode == ErrorCode.GameIdAlreadyExists ? "已經有同名的山莊，換個名字試試。" : "建立山莊失敗，請再試一次。");
    }

    public void OnJoinRoomFailed(short returnCode, string message)
    {
        switch (returnCode)
        {
            case ErrorCode.GameFull: Failed("這間山莊已經客滿。"); break;
            case ErrorCode.GameClosed: Failed("這間山莊的對局已經開始。"); break;
            case ErrorCode.GameDoesNotExist: Failed("這間山莊已經熄燈了。"); break;
            default: Failed("無法入住，請再試一次。"); break;
        }
    }

    public void OnConnectedToMaster()
    {
        if (!PhotonNetwork.InLobby) PhotonNetwork.JoinLobby();
    }

    public void OnJoinedLobby()
    {
        _inLobby = true;
        _rooms.Clear();
        RebuildList();
    }

    public void OnLeftLobby()
    {
        _inLobby = false;
        _rooms.Clear();
        RebuildList();
    }

    public void OnDisconnected(DisconnectCause cause)
    {
        _inLobby = false;
        _rooms.Clear();
        RebuildList();
        if (_busy) Failed("連線中斷。");
    }

    public void OnLobbyStatisticsUpdate(List<TypedLobbyInfo> lobbyStatistics) { }
    public void OnConnected() { }
    public void OnRegionListReceived(RegionHandler regionHandler) { }
    public void OnCustomAuthenticationResponse(Dictionary<string, object> data) { }
    public void OnCustomAuthenticationFailed(string debugMessage) { }
    public void OnFriendListUpdate(List<FriendInfo> friendList) { }
    public void OnCreatedRoom() { }
    public void OnJoinRandomFailed(short returnCode, string message) { }
    public void OnLeftRoom() { }

    public void BacktoStartScene()
    {
        ConnectionGuard.BackToTitle();
    }
}
