using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// 咆哮山莊核心對局總控（MasterClient 權威架構）。依職責拆成四個檔案：
/// - GameManager.cs         開局、玩家名冊、階段狀態機
/// - GameManager.Verdict.cs 投票、遺言、死亡、狼人領袖繼承、勝負與返回等候廳
/// - GameManager.World.cs   門、電腦、屍體搬運、聊天、讀條
/// - GameManager.Sync.cs    斷線保留席位、重新連線後的完整狀態還原
/// 所有查詢一律以 ActorNumber／SlotIndex (0..8) 為鍵；倒數以 PhotonNetwork.Time 同步，零漂移。
/// </summary>
public partial class GameManager : MonoBehaviourPunCallbacks
{
    public static GameManager Instance { get; private set; }

    [Header("對局狀態（供各 UI 與行為腳本讀取）")]
    public Careers playerCareer;
    public bool IsDayTime;
    public bool gameStart;
    public bool playVoteAnimate;
    public bool isPlayerAlive = true;

    // ---------- 名冊 ----------
    private readonly Dictionary<int, PlayerSlotData> _playersByActor = new Dictionary<int, PlayerSlotData>();
    private readonly List<PlayerSlotData> _playersBySlot = new List<PlayerSlotData>();
    private readonly Dictionary<int, PlayerController> _bodiesByActor = new Dictionary<int, PlayerController>();
    private readonly Dictionary<int, GhostController> _ghostsByActor = new Dictionary<int, GhostController>();
    private readonly HashSet<int> _outdoorActors = new HashSet<int>();
    private readonly HashSet<int> _knownDead = new HashSet<int>();

    // ---------- 階段 ----------
    public GamePhase CurrentPhase { get; private set; }
    public int CurrentDay { get; private set; }
    public double PhaseStartServerTime { get; private set; }
    public float PhaseDuration { get; private set; }
    public float RemainingPhaseTime { get; private set; }
    public int ExiledActorNumber { get; private set; }
    public bool WolfTeamUsedBreakTonight { get; private set; }
    public int ActiveMapSeed { get; private set; }
    public MapLayoutMode ActiveMapLayout { get; private set; }
    public PhaseTimingConfig ActiveTimings { get; private set; }
    /// <summary>階段切換的遮蔽轉場進行中：此時尚未完成傳送，一切操作暫停。</summary>
    public bool PhaseChanging { get { return _pendingPhase != null; } }

    public int LocalActorNumber { get; private set; }
    public int LocalSlotIndex { get; private set; }
    public int LocalRoomIndex { get; private set; }
    public int LocalSkinId { get; private set; }

    // ---------- 協作元件 ----------
    public LodgeMapBuilder MapBuilder { get; private set; }
    public NightMask NightMask { get; private set; }
    public PlayerInteractionController Interaction { get; private set; }
    public CorpseDragController CorpseDrag { get; private set; }
    public GameHudOverlay Hud { get; private set; }
    public VoteBehaviors Board { get; private set; }
    public NoteBook Notebook { get; private set; }
    public MicrophoneManager Microphone { get; private set; }
    /// <summary>本地玩家的職業能力；陣亡後為 null。</summary>
    public CareerSkill Skill { get; private set; }

    private LodgeAtmosphere _atmosphere;
    private ComputerBehavior[] _allComputers = new ComputerBehavior[0];
    private DoorBehaviors[] _allDoors = new DoorBehaviors[0];
    private DoorBehaviors _mainGateDoor;
    private bool _phaseTransitionTriggered;
    private Action _pendingPhase;
    private Coroutine _phaseRoutine;
    private int _timingPreset;
    private float _loadProgress;
    private string _loadStatus = "正在等待所有旅人";
    private float _sightTimer;
    private bool _building;
    private int _builtSeed;
    private MapLayoutMode _builtLayout;

    // ==================== 啟動 ====================

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        CurrentPhase = GamePhase.night;
        CurrentDay = 1;
        ExiledActorNumber = -1;
        ActiveTimings = PhaseTimingConfig.FromPreset(TimingPreset.Standard);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        GameEventBus.ClearAll();
        EscapeStack.Clear();
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            SceneFlow.Load(PhotonNetwork.IsConnected ? SceneFlow.Lobby : SceneFlow.Title);
            return;
        }
        EscapeStack.Clear();
        MenuBackdrop.Set(BackdropMode.None, true);
        ToastLayer.TopOffset = 44;
        if (!LoadingScreen.Visible) LoadingScreen.Show("夜幕低垂", _loadStatus, true);
        _loadProgress = 0.22f;
        EnsureSupportComponents();

        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable
        {
            { RoomPropKeys.PlayerScene, SceneFlow.Match }
        });
        if (PhotonNetwork.IsMasterClient) StartCoroutine(WaitForAllPlayersLoadScene());
        else StartCoroutine(CatchUpIfLate());
    }

    /// <summary>場景只需要放攝影機與 GameManager，其餘對局元件都在這裡建立，不依賴手動綁定。</summary>
    private void EnsureSupportComponents()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            GameObject go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = new Vector3(0f, 0f, -10f);
            cam = go.AddComponent<Camera>();
        }
        Ensure<CameraFollow2D>(cam.gameObject);
        Ensure<LodgeLighting>(cam.gameObject);
        NightMask = Ensure<NightMask>(gameObject);
        Interaction = Ensure<PlayerInteractionController>(gameObject);
        CorpseDrag = Ensure<CorpseDragController>(gameObject);
        _atmosphere = Ensure<LodgeAtmosphere>(gameObject);
        Hud = Ensure<GameHudOverlay>(gameObject);
        Board = Ensure<VoteBehaviors>(gameObject);
        Notebook = Ensure<NoteBook>(gameObject);
        Microphone = FindObjectOfType<MicrophoneManager>();
        MapBuilder = FindObjectOfType<LodgeMapBuilder>();
        if (MapBuilder == null) MapBuilder = new GameObject("Map").AddComponent<LodgeMapBuilder>();
    }

    private static T Ensure<T>(GameObject host) where T : Component
    {
        T c = host.GetComponent<T>();
        return c != null ? c : host.AddComponent<T>();
    }

    private IEnumerator WaitForAllPlayersLoadScene()
    {
        // 對局期間斷線者保留席位，等待重新連線
        PhotonNetwork.CurrentRoom.PlayerTtl = ConnectionGuard.MatchPlayerTtl;
        PhotonNetwork.CurrentRoom.EmptyRoomTtl = ConnectionGuard.MatchPlayerTtl;
        float started = Time.unscaledTime;
        while (Time.unscaledTime < started + 20f)
        {
            int ready = 0, total = 0;
            foreach (Player p in PhotonNetwork.PlayerList)
            {
                // 剛好在開局瞬間斷線的人還有幾秒可以趕回來
                if (p.IsInactive && Time.unscaledTime > started + 8f) continue;
                total++;
                object scene;
                if (!p.IsInactive && p.CustomProperties.TryGetValue(RoomPropKeys.PlayerScene, out scene) && (scene as string) == SceneFlow.Match) ready++;
            }
            if (ready >= total) break;
            yield return new WaitForSecondsRealtime(0.2f);
        }
        if (_playersBySlot.Count == 0) MasterInitMatch();
    }

    private static int RoomProp(string key, int fallback)
    {
        object v;
        return PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(key, out v) && v is int ? (int)v : fallback;
    }

    private void MasterInitMatch()
    {
        List<Player> players = new List<Player>();
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (!p.IsInactive) players.Add(p);
        }
        players.Sort((a, b) => a.ActorNumber.CompareTo(b.ActorNumber));
        int count = Math.Min(players.Count, GameConfig.MaxPlayers);
        if (players.Count > count) players.RemoveRange(count, players.Count - count);

        int preset = RoomProp(RoomPropKeys.TimingPreset, (int)TimingPreset.Standard);
        int mapMode = RoomProp(RoomPropKeys.MapLayout, (int)MapLayoutMode.Random);
        int solo = RoomProp(RoomPropKeys.SoloRole, (int)Careers.wolf);
        Careers? soloRole = solo >= 0 && solo <= 4 ? (Careers?)(Careers)solo : null;

        int roleSeed = Guid.NewGuid().GetHashCode();
        int mapSeed = Guid.NewGuid().GetHashCode();
        Careers[] careers = GameRules.AllocateCareers(count, roleSeed, soloRole);
        int[] skins = PlayerSkins.Resolve(players, GameRules.AllocateSkins(count, roleSeed));
        int[] rooms = GameRules.AllocateRoomIndices(count, mapSeed);
        int[] actors = new int[count];
        int[] careerInts = new int[count];
        for (int i = 0; i < count; i++)
        {
            actors[i] = players[i].ActorNumber;
            careerInts[i] = (int)careers[i];
        }
        photonView.RPC("RpcInitMatch", RpcTarget.All, actors, careerInts, skins, rooms, mapSeed, preset, mapMode);
        PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomPropKeys.Flow, RoomPropKeys.FlowDealt } });
        StartCoroutine(WaitForAllPlayersInstantiate());
    }

    [PunRPC]
    private void RpcInitMatch(int[] actorNumbers, int[] careerInts, int[] skins, int[] roomIndices, int mapSeed, int timingPresetInt, int mapLayoutInt)
    {
        string[] names = new string[actorNumbers.Length];
        for (int slot = 0; slot < names.Length; slot++)
        {
            Player p = FindPlayerByActorNumber(actorNumbers[slot]);
            names[slot] = p != null && !string.IsNullOrEmpty(p.NickName) ? PlayerNames.Of(p) : "旅人" + (slot + 1);
        }
        FillRoster(actorNumbers, careerInts, skins, roomIndices, names);
        if (LocalActorNumber <= 0)
        {
            LeaveMissedMatch();
            return;
        }
        ActiveMapSeed = mapSeed;
        ActiveMapLayout = GameRules.ResolveMapLayout((MapLayoutMode)mapLayoutInt, mapSeed);
        _timingPreset = timingPresetInt;
        ActiveTimings = PhaseTimingConfig.FromPreset((TimingPreset)timingPresetInt);
        GameRules.EnsureWolfLeader(_playersBySlot);
        StartCoroutine(BuildMapAndSpawn(null));
    }

    private void FillRoster(int[] actors, int[] careers, int[] skins, int[] rooms, string[] names)
    {
        _playersByActor.Clear();
        _playersBySlot.Clear();
        _outdoorActors.Clear();
        _knownDead.Clear();
        _knownPack.Clear();
        for (int slot = 0; slot < actors.Length; slot++)
        {
            PlayerSlotData data = new PlayerSlotData(actors[slot], slot, rooms[slot], names[slot], (Careers)careers[slot], skins[slot]);
            _playersByActor[data.ActorNumber] = data;
            _playersBySlot.Add(data);
            if (PhotonNetwork.LocalPlayer.ActorNumber != data.ActorNumber) continue;
            LocalActorNumber = data.ActorNumber;
            LocalSlotIndex = slot;
            LocalRoomIndex = data.RoomIndex;
            LocalSkinId = data.SkinId;
            playerCareer = data.Career;
        }
    }

    /// <summary>依種子建置山莊，完成後在自己的客房生成角色。spawnAt 有值時為重新連線後的還原位置。</summary>
    private IEnumerator BuildMapAndSpawn(Vector3? spawnAt)
    {
        // 開局通知與狀態快照可能先後抵達：後到的等前一個完成，不會重複建置或生出第二個角色
        while (_building) yield return null;
        _building = true;
        if (!MapBuilder.IsBuilt || _builtSeed != ActiveMapSeed || _builtLayout != ActiveMapLayout)
        {
            _loadStatus = "正在佈置山莊";
            _builtSeed = ActiveMapSeed;
            _builtLayout = ActiveMapLayout;
            yield return MapBuilder.BuildLodge(ActiveMapSeed, ActiveMapLayout, this, v => _loadProgress = 0.36f + 0.44f * v);
        }
        _allDoors = MapBuilder.AllDoors;
        _allComputers = MapBuilder.AllComputers;
        _mainGateDoor = MapBuilder.MainGateDoor;

        PlayerSlotData engineer = _playersBySlot.Find(p => p.Career == Careers.engineer);
        for (int i = 0; i < _allComputers.Length; i++) _allComputers[i].belongsToEngineer = engineer != null && engineer.RoomIndex == i;

        _loadStatus = "旅人們正在就位";
        if (GetLocalPlayerController() == null && LocalActorNumber > 0)
        {
            PhotonNetwork.Instantiate("Players/Player_" + LocalSkinId, spawnAt ?? GetRoomSpawnPosition(LocalRoomIndex), Quaternion.identity);
        }
        _building = false;
    }

    private IEnumerator WaitForAllPlayersInstantiate()
    {
        float until = Time.unscaledTime + 25f;
        while (Time.unscaledTime < until)
        {
            int missing = 0;
            foreach (PlayerSlotData p in _playersBySlot)
            {
                Player owner = FindPlayerByActorNumber(p.ActorNumber);
                if (owner != null && !owner.IsInactive && !_bodiesByActor.ContainsKey(p.ActorNumber)) missing++;
            }
            if (missing == 0 && MapBuilder.IsBuilt) break;
            yield return new WaitForSecondsRealtime(0.1f);
        }
        photonView.RPC("RpcGameStart", RpcTarget.All);
        // 依照 GDD 遊戲流程，第 1 天由「晚上階段」拉開序幕
        MasterEnterPhase(GamePhase.night, 1, -1);
    }

    [PunRPC]
    private void RpcGameStart()
    {
        if (gameStart) return;
        BeginLocalMatch();
        PlayerSlotData me = GetLocalPlayerData();
        AppendSystemNotebookLog("【暴風雪降臨】你被分配至 " + (LocalRoomIndex + 1) + " 號客房，身分為：" + GameConfig.GetCareerDisplayName(playerCareer) + "。山莊格局：" + GameConfig.GetMapLayoutLabel(ActiveMapLayout) + "。");
        _loadProgress = 1f;
        LoadingScreen.SetProgress(1f, "暴風雪降臨");
        LoadingScreen.Hide(Wipe.Snow, () =>
        {
            if (Hud != null && me != null && !_gameOverTriggered) Hud.ShowRoleReveal(me);
        });
        SweepAbsentSeats();
    }

    /// <summary>啟用本地對局介面與職業（開局與重新連線共用）。</summary>
    private void BeginLocalMatch()
    {
        gameStart = true;
        EnsureSkill();
        Board.InitializeRoster();
        Hud.OnMatchStarted();
        Notebook.OnMatchStarted();
    }

    private void EnsureSkill()
    {
        if (!isPlayerAlive)
        {
            RemoveSkill();
            return;
        }
        if (Skill != null || LocalActorNumber <= 0) return;
        switch (playerCareer)
        {
            case Careers.wolf: Skill = gameObject.AddComponent<WolfBehaviors>(); break;
            case Careers.engineer: Skill = gameObject.AddComponent<EngineerBehaviors>(); break;
            case Careers.doctor: Skill = gameObject.AddComponent<DoctorBehaviors>(); break;
            case Careers.hunter: Skill = gameObject.AddComponent<HunterBehaviors>(); break;
            default: Skill = gameObject.AddComponent<HumanBehaviors>(); break;
        }
    }

    private void RemoveSkill()
    {
        if (Skill == null) return;
        Skill.ClosePanelIfOpen();
        Destroy(Skill);
        Skill = null;
    }

    // ==================== 每幀 ====================

    private void Update()
    {
        FlushStandIns();
        if (!gameStart)
        {
            UpdateLoading();
            return;
        }
        UpdateSightings();
        if (_gameOverTriggered || PhaseDuration <= 0f || !PhotonNetwork.InRoom) return;

        RemainingPhaseTime = Mathf.Max(0f, PhaseDuration - (float)(PhotonNetwork.Time - PhaseStartServerTime));
        if (PhotonNetwork.IsMasterClient && !_phaseTransitionTriggered && RemainingPhaseTime <= 0f)
        {
            _phaseTransitionTriggered = true;
            MasterHandlePhaseTimerExpired();
        }
    }

    /// <summary>把真實進度交給載入畫面：場景 → 等待玩家 → 建置地圖 → 角色就位。</summary>
    private void UpdateLoading()
    {
        if (!LoadingScreen.Visible || !PhotonNetwork.InRoom) return;
        List<Traveller> list = new List<Traveller>();
        int ready = 0;
        if (_playersBySlot.Count == 0)
        {
            foreach (Player p in PhotonNetwork.PlayerList)
            {
                object scene;
                bool here = p.CustomProperties.TryGetValue(RoomPropKeys.PlayerScene, out scene) && (scene as string) == SceneFlow.Match;
                if (here) ready++;
                list.Add(new Traveller { Skin = Mathf.Max(1, PlayerSkins.Of(p)), Ready = here });
            }
            _loadProgress = 0.22f + 0.14f * ready / Mathf.Max(1, list.Count);
        }
        else
        {
            foreach (PlayerSlotData p in _playersBySlot)
            {
                bool here = _bodiesByActor.ContainsKey(p.ActorNumber);
                if (here) ready++;
                list.Add(new Traveller { Skin = p.SkinId, Ready = here });
            }
            if (MapBuilder.IsBuilt) _loadProgress = 0.80f + 0.19f * ready / Mathf.Max(1, list.Count);
        }
        LoadingScreen.SetProgress(_loadProgress, _loadStatus);
        LoadingScreen.SetTravellers(list);
    }

    /// <summary>記住本地玩家親眼確認過的死者（職業面板只會標示玩家本來就知道的死訊）。</summary>
    private void UpdateSightings()
    {
        _sightTimer -= Time.deltaTime;
        if (_sightTimer > 0f) return;
        _sightTimer = 0.4f;
        CameraFollow2D cam = CameraFollow2D.Instance;
        if (cam == null) return;
        Vector2 c = cam.transform.position;
        foreach (PlayerController body in _bodiesByActor.Values)
        {
            if (body == null || body.IsAlive || body.Visibility != EntityVisibility.Visible) continue;
            Vector2 d = (Vector2)body.transform.position - c;
            if (Mathf.Abs(d.x) < 9f && Mathf.Abs(d.y) < 5.5f) _knownDead.Add(body.ActorNumber);
        }
    }

    public bool IsKnownDead(PlayerSlotData p)
    {
        return p != null && !p.IsAlive && (!isPlayerAlive || _knownDead.Contains(p.ActorNumber));
    }

    /// <summary>會議（討論、投票、遺言）期間全員在場，離席當場公布；其他時間的死訊要等到下一場會議。</summary>
    private bool InMeeting
    {
        get { return CurrentPhase == GamePhase.discussion || CurrentPhase == GamePhase.vote || CurrentPhase == GamePhase.lastWords; }
    }

    /// <summary>向所有人公布目前的死者：會議名冊與上方的存活人數同時更新。</summary>
    private void AnnounceDeaths()
    {
        foreach (PlayerSlotData p in _playersBySlot)
        {
            if (p.IsAlive) continue;
            p.DeathAnnounced = true;
            _knownDead.Add(p.ActorNumber);
        }
    }

    // ==================== 階段狀態機 ====================

    private void MasterHandlePhaseTimerExpired()
    {
        switch (CurrentPhase)
        {
            case GamePhase.night: MasterEnterPhase(GamePhase.day, CurrentDay, -1); break;
            case GamePhase.day: MasterEnterPhase(GamePhase.discussion, CurrentDay, -1); break;
            case GamePhase.discussion: MasterEnterPhase(GamePhase.vote, CurrentDay, -1); break;
            case GamePhase.vote: MasterTriggerVoteTally(); break;
            // 遺言結束 -> 放逐者將鎖在大門外，進入下一日夜晚
            case GamePhase.lastWords: MasterEnterPhase(GamePhase.night, CurrentDay + 1, ExiledActorNumber); break;
        }
    }

    public void MasterEnterPhase(GamePhase nextPhase, int nextDay, int exiledActorNumber)
    {
        if (!IsHost || _gameOverTriggered) return;
        photonView.RPC("RpcEnterPhase", RpcTarget.All, (int)nextPhase, nextDay, PhotonNetwork.Time, GetPhaseDuration(nextPhase), exiledActorNumber);
    }

    private float GetPhaseDuration(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.night: return ActiveTimings.nightSeconds;
            case GamePhase.day: return ActiveTimings.daySeconds;
            case GamePhase.discussion: return ActiveTimings.discussionSeconds;
            case GamePhase.vote: return ActiveTimings.voteSeconds;
            case GamePhase.lastWords: return ActiveTimings.lastWordsSeconds;
            default: return 0f;
        }
    }

    [PunRPC]
    private void RpcEnterPhase(int phaseInt, int dayNumber, double startServerTime, float durationSeconds, int exiledActorNumber)
    {
        if (_gameOverTriggered) return;
        FlushPendingPhase();

        GamePhase prev = CurrentPhase;
        CurrentPhase = (GamePhase)phaseInt;
        CurrentDay = dayNumber;
        PhaseStartServerTime = startServerTime;
        PhaseDuration = durationSeconds;
        RemainingPhaseTime = durationSeconds;
        _phaseTransitionTriggered = false;
        if (CurrentPhase == GamePhase.lastWords || CurrentPhase == GamePhase.night) ExiledActorNumber = exiledActorNumber;

        CancelActiveProgressBar();
        // 切換到討論／投票／遺言時，自動放下拖曳中的屍體
        if (CurrentPhase != GamePhase.day && CurrentPhase != GamePhase.night) CorpseDrag.DropCorpse();

        bool relocates = CurrentPhase == GamePhase.night || CurrentPhase == GamePhase.discussion || CurrentPhase == GamePhase.lastWords;
        if (!relocates || LoadingScreen.Visible || ScreenFx.Covered)
        {
            ApplyPhase(prev, exiledActorNumber);
            return;
        }
        // 需要傳送的階段：先遮蔽畫面，在遮蔽期間完成傳送與場景切換，再揭開
        PlayerController me = GetLocalPlayerController();
        if (me != null) me.AddMovementLock("phase");
        _pendingPhase = () => ApplyPhase(prev, exiledActorNumber);
        _phaseRoutine = StartCoroutine(PhaseTransition(CurrentPhase == GamePhase.lastWords ? Wipe.Snow : Wipe.Iris));
        if (CurrentPhase == GamePhase.discussion) Sfx.Play("bell_meeting", 0.9f);
    }

    private IEnumerator PhaseTransition(Wipe wipe)
    {
        ScreenFx.SetCenter(new Vector2(0.5f, 0.5f));
        ScreenFx.Cover(wipe, 0.26f);
        yield return new WaitForSecondsRealtime(0.3f);
        Action apply = _pendingPhase;
        _pendingPhase = null;
        _phaseRoutine = null;
        if (apply != null) apply();
        yield return null;
        ScreenFx.Reveal(wipe, 0.36f);
    }

    /// <summary>上一個轉場還沒完成就收到新階段時，立即補完，任何傳送都不會遺漏。</summary>
    private void FlushPendingPhase()
    {
        if (_pendingPhase == null) return;
        if (_phaseRoutine != null) StopCoroutine(_phaseRoutine);
        Action apply = _pendingPhase;
        _pendingPhase = null;
        _phaseRoutine = null;
        apply();
        ScreenFx.Reveal(Wipe.Dissolve, 0.2f);
    }

    private void ApplyPhase(GamePhase prev, int exiledActor)
    {
        PlayerController me = GetLocalPlayerController();
        if (me != null) me.RemoveMovementLock("phase");
        switch (CurrentPhase)
        {
            case GamePhase.night: ApplyNightPhase(exiledActor); break;
            case GamePhase.day: ApplyDayPhase(prev); break;
            case GamePhase.discussion: ApplyDiscussionPhase(); break;
            case GamePhase.vote: ApplyVotePhase(); break;
            case GamePhase.lastWords: ApplyLastWordsPhase(exiledActor); break;
        }
        RefreshPhasePresentation(false);
        GameEventBus.RaisePhaseChanged(CurrentPhase, CurrentDay, PhaseDuration);
    }

    /// <summary>光照、語音頻道與視野規則（階段切換與重新連線共用）。</summary>
    private void RefreshPhasePresentation(bool instant)
    {
        _atmosphere.SetPhase(CurrentPhase, instant || LoadingScreen.Visible || ScreenFx.Covered);
        if (Microphone != null) Microphone.ApplyPhaseVoiceRules(CurrentPhase, GetLocalPlayerData(), ExiledActorNumber);
        NightMask.RefreshNightVisibility(instant || ScreenFx.Covered || LoadingScreen.Visible);
    }

    private void ApplyNightPhase(int exiledActorForTonight)
    {
        IsDayTime = false;
        WolfTeamUsedBreakTonight = false;
        playVoteAnimate = false;
        _voteTallyStarted = false;
        Board.CloseVotePanel();
        Hud.CloseLastWords();
        ResetAllComputers();

        _outdoorActors.Clear();
        foreach (PlayerSlotData p in _playersBySlot)
        {
            p.IsExiled = p.IsAlive && p.ActorNumber == exiledActorForTonight;
            if (p.IsExiled) _outdoorActors.Add(p.ActorNumber);
        }

        // 所有存活者回到各自客房，被放逐者留在大門外雪地（每個客戶端同時定位，遠端角色不會滑行）
        foreach (PlayerSlotData p in _playersBySlot)
        {
            PlayerController body = p.IsAlive ? GetPlayerBodyByActor(p.ActorNumber) : null;
            if (body == null) continue;
            if (body.IsLocal) body.ClearMovementLocks();
            body.TeleportTo(p.IsExiled ? GetOutdoorExilePosition() : GetRoomSpawnPosition(p.RoomIndex));
        }
        PlayerSlotData me = GetLocalPlayerData();
        if (me != null && me.IsExiled)
        {
            GameEventBus.RaiseToast("你被放逐至山莊大門外！天亮前若無人開門營救將會凍死！", UiTheme.Ice);
        }

        // 客房門：存活非放逐者自動關閉並上鎖；死者／放逐者／空房保持開啟
        for (int r = 0; r < GameConfig.MaxRooms; r++)
        {
            DoorBehaviors door = GetRoomDoor(r);
            if (door == null) continue;
            PlayerSlotData owner = GetPlayerByRoomIndex(r);
            bool shouldLock = owner != null && owner.IsAlive && !owner.IsExiled;
            door.SetDoorStateImmediate(!shouldLock, shouldLock);
        }
        // 山莊大門：夜晚自動關閉並上鎖（非狼人可開鎖營救，狼人僅能破門）
        if (_mainGateDoor != null) _mainGateDoor.SetDoorStateImmediate(false, true);

        if (Skill != null) Skill.OnNightStart();
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayNightMusic();
        if (CurrentDay > 1) Sfx.Play("sting_night", 0.8f);
        AppendSystemNotebookLog("【" + GameConfig.GetDayLabel(CurrentDay) + " 夜晚降臨】房門已自動上鎖，請注意安全。");
    }

    private void ApplyDayPhase(GamePhase prevPhase)
    {
        IsDayTime = true;
        ResetAllComputers();
        if (Skill != null) Skill.OnDayStart();
        // 山莊大門白天自動解鎖開啟，方便外出查看門外屍體
        if (_mainGateDoor != null) _mainGateDoor.SetDoorStateImmediate(true, false);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayDayMusic();
        Sfx.Play("sting_day", 0.8f);

        // 房主結算「天亮仍滯留大門外 -> 凍死」以及第 5 天白天的勝利條件
        if (PhotonNetwork.IsMasterClient && prevPhase == GamePhase.night) StartCoroutine(MasterDayDawnChecks());
        AppendSystemNotebookLog("【" + GameConfig.GetDayLabel(CurrentDay) + " 天亮了】陽光灑入山莊，可以自由探索線索與屍體。");
    }

    private IEnumerator MasterDayDawnChecks()
    {
        yield return new WaitForSeconds(0.2f); // 等待門外狀態同步
        List<PlayerSlotData> frozen = new List<PlayerSlotData>();
        foreach (PlayerSlotData p in _playersBySlot)
        {
            if (!p.IsAlive) continue;
            PlayerController body = GetPlayerBodyByActor(p.ActorNumber);
            if (_outdoorActors.Contains(p.ActorNumber) || (body != null && body.IsOutsideLodge)) frozen.Add(p);
            else p.IsExiled = false; // 成功被營救回山莊
        }
        foreach (PlayerSlotData victim in frozen) CallRpcKillPlayer(-1, victim.ActorNumber, (int)DeathCause.ExileFreeze);
        MasterEvaluateVictory();
    }

    private void ApplyDiscussionPhase()
    {
        IsDayTime = true;
        _skipDiscussionVoters.Clear();
        _votesBySlot.Clear();
        playVoteAnimate = false;
        _voteTallyStarted = false;
        if (Skill != null) Skill.ClosePanelIfOpen();
        AnnounceDeaths();
        foreach (PlayerSlotData p in _playersBySlot)
        {
            Vector3 seat = GetLobbySeatPosition(p.SlotIndex);
            Vector2 toTable = MapBuilder.TablePosition - seat;
            PlayerController body = p.IsAlive ? GetPlayerBodyByActor(p.ActorNumber) : null;
            if (body == null) continue;
            if (body.IsLocal) body.ClearMovementLocks();
            body.TeleportTo(seat, CharacterView.DirectionOf(toTable, Facing.Down));
        }
        GhostController ghost = GetLocalGhostController();
        if (ghost != null) ghost.TeleportTo(GetLobbySeatPosition(LocalSlotIndex));
        _outdoorActors.Clear();
        Board.EnterDiscussionMode();
        AppendSystemNotebookLog("【討論階段】全體倖存者已聚集大廳，請自由發言討論可疑對象！");
    }

    private void ApplyVotePhase()
    {
        IsDayTime = true;
        _votesBySlot.Clear();
        playVoteAnimate = false;
        _voteTallyStarted = false;
        Board.EnterVotingMode();
        Sfx.Play("sting_vote", 0.85f);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayNightMusic();
        AppendSystemNotebookLog("【投票階段】請在 " + Mathf.RoundToInt(PhaseDuration) + " 秒內選出要放逐的玩家或棄票！");
    }

    private void ApplyLastWordsPhase(int exiledActorNumber)
    {
        IsDayTime = true;
        ExiledActorNumber = exiledActorNumber;
        Board.CloseVotePanel();
        PlayerSlotData exiled = GetPlayerDataByActor(exiledActorNumber);
        Hud.ShowLastWords(exiled, exiledActorNumber == LocalActorNumber);
        Sfx.Play("sting_exile", 0.85f);
        AppendSystemNotebookLog("【遺言階段】" + (exiled != null ? exiled.NickName : "放逐者") + " 遭到投票放逐，正在發表遺言...");
        GameEventBus.RaisePlayerExiled(exiled);
    }

    // ==================== 名冊與查詢 ====================

    public void AppendSystemNotebookLog(string text)
    {
        if (Notebook != null) Notebook.AppendSystemMessage(text);
    }

    public void RegisterPlayerBody(PlayerController pc)
    {
        if (pc == null || pc.ActorNumber <= 0) return;
        PlayerController old;
        // 重新連線後，網路物件重新出現時取代先前的替身
        if (_bodiesByActor.TryGetValue(pc.ActorNumber, out old) && old != null && old != pc) Destroy(old.gameObject);
        _bodiesByActor[pc.ActorNumber] = pc;
        RestoreBody(pc);
    }

    public void RegisterPlayerGhost(GhostController gc)
    {
        if (gc != null && gc.ActorNumber > 0) _ghostsByActor[gc.ActorNumber] = gc;
    }

    public void UnregisterPlayerGhost(GhostController gc)
    {
        GhostController cur;
        if (_ghostsByActor.TryGetValue(gc.ActorNumber, out cur) && cur == gc) _ghostsByActor.Remove(gc.ActorNumber);
    }

    public PlayerController GetLocalPlayerController()
    {
        return GetPlayerBodyByActor(LocalActorNumber);
    }

    public GhostController GetLocalGhostController()
    {
        GhostController gc;
        return _ghostsByActor.TryGetValue(LocalActorNumber, out gc) ? gc : null;
    }

    public PlayerController GetPlayerBodyByActor(int actorNumber)
    {
        PlayerController pc;
        return _bodiesByActor.TryGetValue(actorNumber, out pc) ? pc : null;
    }

    public Dictionary<int, PlayerController>.ValueCollection GetAllPlayerBodies()
    {
        return _bodiesByActor.Values;
    }

    public Dictionary<int, GhostController>.ValueCollection GetAllGhosts()
    {
        return _ghostsByActor.Values;
    }

    public PlayerSlotData GetLocalPlayerData()
    {
        return GetPlayerDataByActor(LocalActorNumber);
    }

    public PlayerSlotData GetPlayerDataByActor(int actorNumber)
    {
        PlayerSlotData d;
        return _playersByActor.TryGetValue(actorNumber, out d) ? d : null;
    }

    public PlayerSlotData GetPlayerDataBySlot(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < _playersBySlot.Count ? _playersBySlot[slotIndex] : null;
    }

    public PlayerSlotData GetPlayerByRoomIndex(int roomIndex)
    {
        return _playersBySlot.Find(p => p.RoomIndex == roomIndex);
    }

    public IReadOnlyList<PlayerSlotData> GetAllPlayers()
    {
        return _playersBySlot;
    }

    public DoorBehaviors[] GetAllDoors()
    {
        return _allDoors;
    }

    public ComputerBehavior[] GetAllComputers()
    {
        return _allComputers;
    }

    public DoorBehaviors GetDoorByKey(int doorKey)
    {
        foreach (DoorBehaviors d in _allDoors)
        {
            if (d != null && d.doorKey == doorKey) return d;
        }
        return null;
    }

    public DoorBehaviors GetRoomDoor(int roomIndex)
    {
        foreach (DoorBehaviors d in _allDoors)
        {
            if (d != null && !d.isMainGate && d.roomIndex == roomIndex) return d;
        }
        return null;
    }

    public Vector3 GetRoomSpawnPosition(int roomIndex)
    {
        return MapBuilder.GetRoomSpawnPosition(roomIndex);
    }

    public Vector3 GetLobbySeatPosition(int slotIndex)
    {
        return MapBuilder.GetLobbySeatPosition(slotIndex);
    }

    public Vector3 GetOutdoorExilePosition()
    {
        return MapBuilder.GetOutdoorExilePosition();
    }

    /// <summary>畫面上方顯示的存活人數，只在會議時更新。</summary>
    public int ShownAliveCount
    {
        get { return VisibilityRules.ShownAliveCount(_playersBySlot); }
    }

    /// <summary>實際存活人數；只用於會議中的計票，不可以在夜晚或白天顯示給玩家。</summary>
    public int AlivePeopleCount()
    {
        int count = 0;
        foreach (PlayerSlotData p in _playersBySlot)
        {
            if (p.IsAlive) count++;
        }
        return count;
    }

    public Player FindPlayerByActorNumber(int actorNumber)
    {
        Player p;
        return PhotonNetwork.CurrentRoom != null && PhotonNetwork.CurrentRoom.Players.TryGetValue(actorNumber, out p) ? p : null;
    }
}
