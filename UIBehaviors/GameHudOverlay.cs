using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 對局介面總管：組合時鐘、身分卡、能力格、互動提示、讀條、區域名牌、右上工具列與各個全螢幕演出，
/// 並依遊戲狀態決定何時該出現、何時該讓開（會議、遺言、結局期間只保留必要的工具列）。
/// 各元件本身在 UI/Game 之下，彼此獨立。
/// </summary>
public class GameHudOverlay : UiScreen
{
    private GameManager _gm;
    private RectTransform _hud;
    private CanvasGroup _hudGroup;
    private RectTransform _tools;
    private HudAreaPlaque _area;
    private HudProgress _progress;
    private PhaseSplash _splash;
    private HudToolButton _noteButton;
    private HudToolButton _chatButton;
    private HudToolButton _micButton;
    private HudToolButton _gearButton;
    private RoleRevealView _reveal;
    private LastWordsView _lastWords;
    private GameOverView _gameOver;
    private bool _started;
    private float _hudAlpha;
    private int _micState = -1;
    private string _micChannel;

    public ChatPanel Chat { get; private set; }
    /// <summary>身分揭曉畫面是否開啟中。</summary>
    public bool RevealOpen { get { return _reveal != null; } }

    private void Awake()
    {
        _hud = NewRoot(UiLayer.Hud, "MatchHud");
        _hudGroup = UiKit.Group(_hud);
        _hudGroup.alpha = 0f;
        HudFrost.Create(_hud);
        HudPrompts.Create(_hud);
        _progress = HudProgress.Create(_hud);
        HudClock.Create(_hud);
        HudIdentity.Create(_hud, ReviewRole);
        HudSkill.Create(_hud);
        _area = HudAreaPlaque.Create(_hud);

        _splash = PhaseSplash.Create(NewRoot(UiLayer.Toast, "PhaseSplash"));
        Chat = gameObject.AddComponent<ChatPanel>();
        gameObject.AddComponent<DoorLabels>();
        gameObject.AddComponent<Nameplates>();
        gameObject.AddComponent<SkillMarkers>();

        _tools = NewRoot(UiLayer.Meeting, "MatchTools");
        _noteButton = Tool(0, "notebook", "推理筆記（N）", () => _gm.Notebook.Toggle(), "Btn_Notebook");
        _chatButton = Tool(1, "chat", "聊天（Enter）", () => Chat.Toggle(), "Btn_Chat");
        _micButton = Tool(2, "mic_off", "麥克風（V）", () => GameInput.Press(KeyCode.V), "Btn_MicToggle");
        _gearButton = Tool(3, "gear", "設定（Esc）", Settings.Open, "Btn_MatchSettings");
        _tools.gameObject.SetActive(false);

        GameEventBus.OnPhaseChanged += OnPhase;
        GameEventBus.OnLocalAreaChanged += OnArea;
    }

    protected override void OnDestroy()
    {
        GameEventBus.OnPhaseChanged -= OnPhase;
        GameEventBus.OnLocalAreaChanged -= OnArea;
        if (_lastWords != null) _lastWords.Close();
        TerminalPanel.CloseAny();
        SelectionPanel.CloseCurrent();
        base.OnDestroy();
    }

    private HudToolButton Tool(int index, string icon, string tooltip, UnityEngine.Events.UnityAction action, string objectName)
    {
        return new HudToolButton(_tools, icon, tooltip, action, objectName);
    }

    public void OnMatchStarted()
    {
        _gm = GameManager.Instance;
        _started = true;
        _tools.gameObject.SetActive(true);
    }

    // ---------- 每幀狀態 ----------

    private void Update()
    {
        if (!_started || _gm == null) return;
        bool boardOpen = _gm.Board != null && _gm.Board.IsOpen;
        bool full = _lastWords != null || _gameOver != null;
        bool show = !boardOpen && !full && _reveal == null;
        _hudAlpha = Mathf.MoveTowards(_hudAlpha, show ? 1f : 0f, Time.unscaledDeltaTime / UiTheme.Panel);
        _hudGroup.alpha = _hudAlpha;
        _hudGroup.blocksRaycasts = show;
        _tools.SetAsLastSibling();
        RefreshTools();
    }

    private void RefreshTools()
    {
        int x = 0;
        x = Place(_gearButton, x, true);
        MicrophoneManager mic = _gm.Microphone;
        x = Place(_micButton, x, mic != null);
        x = Place(_chatButton, x, Chat.Available);
        Place(_noteButton, x, true);
        _noteButton.SetBadge(_gm.Notebook.IsOpen ? 0 : _gm.Notebook.Unread);
        _chatButton.SetBadge(Chat.Unread);
        _noteButton.Button.Picked = _gm.Notebook.IsOpen;
        _chatButton.Button.Picked = Chat.IsOpen;
        if (mic == null) return;
        int state = !mic.CanTransmitNow ? 0 : mic.isMicrophoneEnabled ? 2 : 1;
        if (state == _micState && _micChannel == mic.ActiveChannelLabel) return;
        _micState = state;
        _micChannel = mic.ActiveChannelLabel;
        _micButton.Button.SetIcon(state == 2 ? "mic" : "mic_off");
        _micButton.Button.SetStyle(state == 2 ? ButtonStyle.Teal : ButtonStyle.Secondary);
        _micButton.Button.interactable = state != 0;
        _micButton.Tooltip = state == 0 ? _micChannel : (state == 2 ? "關閉" : "開啟") + "麥克風（V）\n" + _micChannel;
    }

    private static int Place(HudToolButton tool, int x, bool visible)
    {
        if (tool.Button.gameObject.activeSelf != visible) tool.Button.gameObject.SetActive(visible);
        if (!visible) return x;
        UiKit.At(tool.Button, Anchor.TopRight, -UiTheme.Pad - x, -7f, 26f, 26f);
        return x + 28;
    }

    // ---------- 事件 ----------

    private void OnArea(string area)
    {
        if (!_started || _gm == null || _gm.PhaseChanging) return;
        if (_gm.CurrentPhase == GamePhase.night || _gm.CurrentPhase == GamePhase.day) _area.Show(area);
    }

    private void OnPhase(GamePhase phase, int day, float seconds)
    {
        _splash.Cancel();
        if (_reveal != null || LoadingScreen.Visible) return;
        Announce(phase, day);
    }

    private void Announce(GamePhase phase, int day)
    {
        string label = GameConfig.GetDayLabel(day);
        switch (phase)
        {
            case GamePhase.night:
                PlayerSlotData me = _gm != null ? _gm.GetLocalPlayerData() : null;
                bool wolf = me != null && me.IsAlive && me.IsWolf;
                string tip = me == null || !me.IsAlive ? "亡者們，看著這一夜如何發展" : me.IsExiled ? "你被留在大門外，設法讓人救你進去" : wolf ? "狩獵的時間到了" : "鎖好房門，留意門外的腳步";
                _splash.Play("moon", label + "・夜幕降臨", tip, UiTheme.Traveler, false);
                break;
            case GamePhase.day:
                _splash.Play("sun", label + "・天亮了", "搜查線索，留意屍體與門上的痕跡", UiTheme.Gold, false);
                break;
            case GamePhase.discussion:
                _splash.Play("bell", "緊急會議", "所有人回到大廳，找出誰是狼人", UiTheme.Ribbon, true);
                break;
            case GamePhase.vote:
                _splash.Play("vote", "投票開始", "選出一名要放逐的人，或是棄票", UiTheme.Danger, true, 1.1f);
                break;
        }
    }

    // ---------- 身分與死亡 ----------

    public void ShowRoleReveal(PlayerSlotData me)
    {
        if (_reveal != null || me == null || _gm == null || _gm.CurrentPhase == GamePhase.gameOver) return;
        _splash.Cancel();
        _reveal = RoleRevealView.Open(NewRoot(UiLayer.Modal, "RoleReveal"), me, false, () =>
        {
            _reveal = null;
            if (_gm != null && _gm.CurrentPhase == GamePhase.night) Announce(GamePhase.night, _gm.CurrentDay);
        });
    }

    /// <summary>點擊身分卡：重新查看自己的身分說明。</summary>
    private void ReviewRole()
    {
        if (_reveal != null || _gm == null || _gm.GetLocalPlayerData() == null || _gm.PhaseChanging) return;
        Sfx.Play("ui_open", 0.6f);
        _reveal = RoleRevealView.Open(NewRoot(UiLayer.Modal, "RoleReview"), _gm.GetLocalPlayerData(), true, () => _reveal = null);
    }

    private void DropReveal()
    {
        if (_reveal != null) Destroy(_reveal.gameObject);
        _reveal = null;
    }

    public void ShowDeath(DeathCause cause)
    {
        if (_gm == null) return;
        _splash.Cancel();
        DropReveal();
        DeathView.Open(NewRoot(UiLayer.Modal, "Death"), cause, _gm.LocalSkinId);
    }

    // ---------- 讀條 ----------

    public void ShowProgress(string label, string icon)
    {
        _progress.Show(label, icon, icon == "door_break");
    }

    public void SetProgress(float value)
    {
        _progress.SetValue(value);
    }

    public void HideProgress(bool completed)
    {
        _progress.Hide(completed);
    }

    // ---------- 遺言與結局 ----------

    public void ShowLastWords(PlayerSlotData exiled, bool isLocal)
    {
        CloseLastWords();
        _splash.Cancel();
        Chat.Close();
        _lastWords = LastWordsView.Open(NewRoot(UiLayer.Meeting, "LastWords"), exiled, isLocal);
    }

    public void CloseLastWords()
    {
        if (_lastWords == null) return;
        _lastWords.Close();
        _lastWords = null;
    }

    public void ShowGameOver(VictoryResult result)
    {
        if (_gameOver != null) return;
        _splash.Cancel();
        CloseLastWords();
        TerminalPanel.CloseAny();
        SelectionPanel.CloseCurrent();
        DropReveal();
        _gameOver = GameOverView.Open(NewRoot(UiLayer.Meeting, "GameOver"), result);
    }

    /// <summary>重新連線還原狀態後，強制所有元件重新整理。</summary>
    public void Refresh()
    {
        _micState = -1;
        _progress.Hide(false);
    }
}
