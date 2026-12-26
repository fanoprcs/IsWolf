using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 連線守門員（跨場景常駐）：統一處理連線、離房、斷線與重新連線，各場景不再各自猜測斷線原因。
/// - 對局中斷線：保留玩家位置 30 秒並嘗試重新加入同一房間，成功後由 GameManager 向房主索取完整狀態。
/// - 等待房間／大廳斷線：重新連線並回到原本的房間或大廳。
/// - 逾時或房間已關閉：顯示原因並提供返回，不會停在無回應的畫面。
/// </summary>
public class ConnectionGuard : MonoBehaviourPunCallbacks
{
    /// <summary>對局中斷線後保留席位的時間（毫秒）。</summary>
    public const int MatchPlayerTtl = 30000;
    /// <summary>等候廳斷線後保留席位的時間（毫秒）。伺服器只接受保留時間大於 0 的房間重新加入。</summary>
    public const int RoomPlayerTtl = 20000;
    private const float ConnectTimeout = 14f;

    private enum Outcome
    {
        Pending,
        Ok,
        Gone,
        Retry
    }

    private static ConnectionGuard _i;

    private bool _leaving;
    private bool _connecting;
    private bool _recovering;
    private bool _cancel;
    private Outcome _outcome;
    private string _lastRoom = string.Empty;
    private bool _seatLost;
    private bool _toTitle;
    private bool _quitRequested;
    private bool _quitting;
    private bool _roomGone;
    private string _goneReason = string.Empty;
    private float _connectStarted;

    private RectTransform _dim;
    private RectTransform _window;
    private Text _title;
    private Text _message;
    private PixelBar _bar;
    private PixelButton _retry;
    private PixelButton _back;
    private Image _icon;

    public static bool Recovering { get { return _i != null && _i._recovering; } }

    private void Awake()
    {
        _i = this;
        Application.wantsToQuit += OnWantsToQuit;
    }

    private void OnDestroy()
    {
        Application.wantsToQuit -= OnWantsToQuit;
    }

    /// <summary>直接關閉視窗時也先正常離房，其他人不必等席位保留時間過完。</summary>
    private bool OnWantsToQuit()
    {
        bool inRoom = PhotonNetwork.InRoom || PhotonNetwork.NetworkClientState == ClientState.Leaving;
        if (_quitting || !inRoom) return true;
        Quit();
        return false;
    }

    // ---------- 主動操作 ----------

    /// <summary>主選單：連線至伺服器後進入大廳。</summary>
    public static void Connect()
    {
        _i.ConnectInternal();
    }

    private void ConnectInternal()
    {
        if (_connecting) return;
        PhotonNetwork.AutomaticallySyncScene = true;
        LoadingScreen.Show("前往咆哮山莊", "正在連線");
        if (PhotonNetwork.IsConnectedAndReady)
        {
            SceneFlow.Load(SceneFlow.Lobby);
            return;
        }
        _connecting = true;
        _connectStarted = Time.unscaledTime;
        if (!ConnectWithSettings() && PhotonNetwork.NetworkClientState == ClientState.Disconnected)
        {
            ConnectFailed("連線設定無效，請重新安裝遊戲後再試。");
        }
    }

    /// <summary>
    /// 依 PhotonServerSettings 連線。區域固定寫在該設定的 Fixed Region：若留空讓每台電腦各自挑最快的區域，
    /// 朋友之間會被分到不同伺服器，互相看不到房間。
    /// </summary>
    private static bool ConnectWithSettings()
    {
        bool started = PhotonNetwork.ConnectUsingSettings();
        PhotonNetwork.GameVersion = Application.version; // 不同版本的網路訊息可能不相容，房間分開列出；連線時會被設定檔覆寫，所以放在後面
        return started;
    }

    private void ConnectFailed(string reason)
    {
        _connecting = false;
        if (PhotonNetwork.NetworkClientState != ClientState.Disconnected) PhotonNetwork.Disconnect();
        LoadingScreen.Fail("無法連上山莊", reason, "再試一次", ConnectInternal, "返回", () => SceneFlow.Load(SceneFlow.Title));
    }

    /// <summary>離開目前房間並回到大廳。</summary>
    public static void LeaveRoom(string message = "返回登記櫃檯")
    {
        _i._leaving = true;
        LoadingScreen.Show("離開山莊", message);
        ReleaseRoom();
        if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom(false);
        else _i.OnLeftRoom();
    }

    /// <summary>最後一位主動離開的人不需要保留空房間（保留時間只給斷線重連使用）。</summary>
    private static void ReleaseRoom()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.PlayerCount <= 1) PhotonNetwork.CurrentRoom.EmptyRoomTtl = 0;
    }

    /// <summary>中斷連線並回到主選單。</summary>
    public static void BackToTitle()
    {
        _i._leaving = _i._toTitle = true;
        SceneFlow.Load(SceneFlow.Title);
        if (PhotonNetwork.IsConnected) PhotonNetwork.Disconnect();
        _i.StartCoroutine(_i.ClearLeaving());
    }

    private IEnumerator ClearLeaving()
    {
        yield return new WaitForSecondsRealtime(1.5f);
        _leaving = _toTitle = false;
    }

    /// <summary>離開遊戲：先正常離房，讓其他玩家立即得知，而不是等待逾時。</summary>
    public static void Quit()
    {
        if (_i._quitRequested) return;
        _i._quitRequested = true;
        _i.StartCoroutine(_i.QuitRoutine());
    }

    private IEnumerator QuitRoutine()
    {
        _leaving = true;
        ScreenFx.Cover(Wipe.Iris, 0.4f);
        yield return ScreenFx.Settle();
        if (PhotonNetwork.InRoom)
        {
            ReleaseRoom();
            PhotonNetwork.LeaveRoom(false);
        }
        // 等伺服器確認離房才結束程式；太早關閉的話，其他人會以為是斷線而保留席位
        float until = Time.unscaledTime + 1.5f;
        while (PhotonNetwork.NetworkClientState == ClientState.Leaving && Time.unscaledTime < until) yield return null;
        _quitting = true;
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void Update()
    {
        if (_connecting && Time.unscaledTime - _connectStarted > ConnectTimeout)
        {
            ConnectFailed("連線逾時。請檢查網路狀態後再試一次。");
        }
    }

    // ---------- Photon 回呼 ----------

    public override void OnConnectedToMaster()
    {
        if (_connecting)
        {
            _connecting = false;
            SceneFlow.Load(SceneFlow.Lobby);
            return;
        }
        if (!_recovering) return;
        string scene = SceneFlow.Active;
        if (scene == SceneFlow.Match && _lastRoom.Length > 0) PhotonNetwork.RejoinRoom(_lastRoom);
        else if (scene == SceneFlow.Room && _lastRoom.Length > 0 && !_seatLost) PhotonNetwork.RejoinRoom(_lastRoom);
        else if (scene == SceneFlow.Room && _lastRoom.Length > 0) PhotonNetwork.JoinRoom(_lastRoom);
        else _outcome = Outcome.Ok;
    }

    public override void OnJoinedRoom()
    {
        _lastRoom = PhotonNetwork.CurrentRoom.Name;
        if (_recovering) _outcome = Outcome.Ok;
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (!_recovering) return;
        bool noSeat = returnCode == ErrorCode.JoinFailedWithRejoinerNotFound || returnCode == ErrorCode.OperationNotAllowedInCurrentState;
        if (noSeat && SceneFlow.Active == SceneFlow.Room && !_seatLost)
        {
            // 等候廳的席位已經釋出，改以新訪客的身分加入（此時已回到主伺服器，PUN 不會再通知 OnConnectedToMaster）
            _seatLost = true;
            if (!PhotonNetwork.JoinRoom(_lastRoom)) _outcome = Outcome.Retry;
            return;
        }
        // 伺服器尚未察覺舊連線中斷時會暫時拒絕，稍後重試即可
        _outcome = returnCode == ErrorCode.JoinFailedFoundActiveJoiner ? Outcome.Retry : Outcome.Gone;
        _goneReason = GoneReason(returnCode, SceneFlow.Active == SceneFlow.Match);
    }

    public override void OnLeftRoom()
    {
        if (!_leaving || _toTitle) return; // 正要回主選單時，不必再繞去大廳
        _leaving = false;
        _lastRoom = string.Empty;
        SceneManager.LoadScene(SceneFlow.Lobby);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        if (_leaving || cause == DisconnectCause.ApplicationQuit) return;
        if (_connecting)
        {
            ConnectFailed(Explain(cause));
            return;
        }
        if (_recovering)
        {
            if (_outcome == Outcome.Pending) _outcome = Outcome.Retry;
            return;
        }
        if (SceneFlow.Active == SceneFlow.Title) return;
        StartCoroutine(Recover());
    }

    private static string Explain(DisconnectCause cause)
    {
        switch (cause)
        {
            case DisconnectCause.MaxCcuReached: return "目前線上旅人已滿，請稍後再試。";
            case DisconnectCause.InvalidAuthentication:
            case DisconnectCause.CustomAuthenticationFailed: return "伺服器拒絕了這次連線，請更新遊戲版本。";
            case DisconnectCause.ExceptionOnConnect:
            case DisconnectCause.DnsExceptionOnConnect:
            case DisconnectCause.ServerAddressInvalid: return "找不到伺服器。請檢查網路狀態後再試一次。";
            case DisconnectCause.ClientTimeout:
            case DisconnectCause.ServerTimeout: return "連線逾時。請檢查網路狀態後再試一次。";
            default: return "連不上伺服器。請檢查網路狀態後再試一次。";
        }
    }

    private static string GoneReason(short code, bool match)
    {
        switch (code)
        {
            case ErrorCode.GameDoesNotExist: return match ? "這場對局已經結束。" : "這間山莊已經熄燈了。";
            case ErrorCode.GameClosed: return "對局已在你離線時開始。";
            case ErrorCode.GameFull: return "席位已經由其他旅人補上。";
            default: return match ? "離開太久，席位已經釋出。" : "這間山莊已經不再接受入住。";
        }
    }

    // ---------- 重新連線 ----------

    private IEnumerator Recover()
    {
        _recovering = true;
        _cancel = false;
        _seatLost = false;
        bool match = SceneFlow.Active == SceneFlow.Match;
        bool inRoom = match || SceneFlow.Active == SceneFlow.Room;
        float limit = match ? MatchPlayerTtl / 1000f - 2f : RoomPlayerTtl / 1000f;
        float start = Time.unscaledTime;
        OpenWindow(match);
        int attempt = 0;
        bool gone = false;

        while (!_cancel && Time.unscaledTime - start < limit)
        {
            attempt++;
            _outcome = Outcome.Pending;
            bool started = inRoom && attempt == 1 ? PhotonNetwork.ReconnectAndRejoin() : PhotonNetwork.Reconnect();
            if (!started) started = ConnectWithSettings();
            float until = Time.unscaledTime + 9f;
            while (_outcome == Outcome.Pending && Time.unscaledTime < until && !_cancel && Time.unscaledTime - start < limit)
            {
                Tick(start, limit, attempt);
                yield return null;
            }
            if (_outcome == Outcome.Ok) break;
            if (_outcome == Outcome.Gone)
            {
                gone = true;
                break;
            }
            if (PhotonNetwork.NetworkClientState != ClientState.Disconnected)
            {
                PhotonNetwork.Disconnect();
                until = Time.unscaledTime + 2f;
                while (PhotonNetwork.NetworkClientState != ClientState.Disconnected && Time.unscaledTime < until) yield return null;
            }
            until = Time.unscaledTime + Mathf.Min(0.8f * attempt, 2.4f);
            while (Time.unscaledTime < until && !_cancel)
            {
                Tick(start, limit, attempt);
                yield return null;
            }
        }

        _recovering = false;
        if (_outcome == Outcome.Ok && !_cancel)
        {
            CloseWindow();
            if (match && SceneFlow.Active == SceneFlow.Match && GameManager.Instance != null) GameManager.Instance.OnRejoined();
            GameEventBus.RaiseToast("已重新連線。", UiTheme.Good);
            yield break;
        }
        if (_cancel)
        {
            CloseWindow();
            BackToTitle();
            yield break;
        }
        ShowFailure(gone, gone ? _goneReason : "嘗試多次仍無法連上伺服器。");
    }

    private void Tick(float start, float limit, int attempt)
    {
        float left = Mathf.Max(0f, limit - (Time.unscaledTime - start));
        _bar.Value = left / limit;
        _message.text = "正在重新連線（第 " + attempt + " 次）\n" + (SceneFlow.Active == SceneFlow.Lobby ? "剩餘時間 " : "席位保留 ") + Mathf.CeilToInt(left) + " 秒";
        _icon.sprite = WhArt.Icon(Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0 ? "wifi" : "wifi_off");
    }

    private void OpenWindow(bool match)
    {
        if (_dim == null)
        {
            RectTransform layer = UiRoot.FullLayer(UiLayer.Connection);
            _dim = (RectTransform)UiKit.Fill(UiKit.Solid(layer, UiTheme.WithAlpha(UiTheme.Ink, 0.78f), "Dim", true)).transform;
            Image panel = UiKit.Panel(UiRoot.Layer(UiLayer.Connection), "panel_wood", "Reconnect");
            _window = UiKit.At((RectTransform)panel.transform, Anchor.Center, 0f, 0f, 320f, 132f);
            _icon = UiKit.Icon(_window, "wifi");
            UiKit.At(_icon, Anchor.TopLeft, 20f, -20f, 16f, 16f);
            _title = UiKit.Label(_window, string.Empty, UiTheme.Gold);
            UiKit.At(_title, Anchor.TopLeft, 42f, -21f, 250f, 16f);
            _message = UiKit.Label(_window, string.Empty, UiTheme.Paper);
            UiKit.At(_message, Anchor.TopLeft, 20f, -42f, 280f, 34f);
            _bar = UiKit.Bar(_window, "bar_teal", "Remaining");
            UiKit.At(_bar, Anchor.Top, 0f, -78f, 280f, 14f);
            _back = UiKit.Button(_window, ButtonStyle.Secondary, "回主選單", "exit", OnBack, "Btn_ReconnectBack");
            _retry = UiKit.Button(_window, ButtonStyle.Primary, "再試一次", "refresh", OnRetry, "Btn_ReconnectRetry");
            UiKit.At(_retry, Anchor.BottomRight, -18f, 14f, 100f, 26f);
        }
        _title.text = match ? "與山莊失去聯繫" : "連線中斷";
        _title.color = UiTheme.Gold;
        _bar.gameObject.SetActive(true);
        _retry.gameObject.SetActive(false);
        UiKit.At(_back, Anchor.Bottom, 0f, 12f, 100f, 26f);
        _dim.gameObject.SetActive(true);
        PanelMotion.Open(_window);
        Sfx.Play("ui_error", 0.7f);
    }

    /// <summary>gone：連線已恢復，但原本的房間回不去，改為帶玩家回到大廳。</summary>
    private void ShowFailure(bool gone, string reason)
    {
        _roomGone = gone;
        _retry.Label = gone ? "回到大廳" : "再試一次";
        _retry.SetIcon(gone ? "home" : "refresh");
        _title.text = gone ? "無法回到山莊" : "無法重新連線";
        _title.color = UiTheme.Danger;
        _message.text = reason;
        _icon.sprite = WhArt.Icon("wifi_off");
        _bar.gameObject.SetActive(false);
        _retry.gameObject.SetActive(true);
        UiKit.At(_back, Anchor.BottomRight, -126f, 14f, 100f, 26f);
        Sfx.Play("ui_error", 0.8f);
    }

    private void CloseWindow()
    {
        if (_dim == null) return;
        _dim.gameObject.SetActive(false);
        PanelMotion.Close(_window);
    }

    private void OnRetry()
    {
        if (_recovering) return;
        if (_roomGone && PhotonNetwork.IsConnected)
        {
            CloseWindow();
            LeaveRoom();
            return;
        }
        StartCoroutine(Recover());
    }

    private void OnBack()
    {
        if (_recovering)
        {
            _cancel = true;
            return;
        }
        CloseWindow();
        BackToTitle();
    }
}
