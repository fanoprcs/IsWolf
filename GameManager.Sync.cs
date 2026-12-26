using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

// 斷線席位保留、離線者屍體替身，以及重新連線後的完整狀態還原。
public partial class GameManager
{
    private struct StandIn
    {
        public PlayerSlotData Data;
        public Vector3 Position;
    }

    private readonly HashSet<int> _inactive = new HashSet<int>();
    private readonly Dictionary<int, Vector3> _lastPositions = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, Vector3> _restorePositions = new Dictionary<int, Vector3>();
    private readonly List<StandIn> _pendingStandIns = new List<StandIn>();
    private float _restoreUntil;
    private bool _restoring;

    /// <summary>玩家目前是否斷線中（席位仍保留）。</summary>
    public bool IsReconnecting(int actorNumber) { return _inactive.Contains(actorNumber); }

    // ==================== 離線者的屍體 ====================

    /// <summary>角色物件被移除時呼叫。死者離線後改由本地替身呈現，屍體不會憑空消失。</summary>
    public void OnBodyDestroyed(PlayerController pc)
    {
        PlayerController cur;
        if (!_bodiesByActor.TryGetValue(pc.ActorNumber, out cur) || cur != pc) return;
        _bodiesByActor.Remove(pc.ActorNumber);
        _lastPositions[pc.ActorNumber] = pc.transform.position;
        PlayerSlotData data = GetPlayerDataByActor(pc.ActorNumber);
        if (!gameStart || !PhotonNetwork.InRoom || data == null || data.IsAlive || data.CauseOfDeath == DeathCause.Disconnect) return;
        if (CurrentPhase != GamePhase.gameOver) _pendingStandIns.Add(new StandIn { Data = data, Position = pc.transform.position });
    }

    /// <summary>延後到下一次 Update 才建立：場景卸載時不會再產生新物件。</summary>
    private void FlushStandIns()
    {
        if (_pendingStandIns.Count == 0) return;
        foreach (StandIn s in _pendingStandIns)
        {
            if (!_bodiesByActor.ContainsKey(s.Data.ActorNumber)) PlayerController.CreateStandIn(s.Data, s.Position);
        }
        _pendingStandIns.Clear();
    }

    /// <summary>重新連線後，網路物件會在原始生成點重新出現；依快照把每個人放回正確位置。</summary>
    private void RestoreBody(PlayerController pc)
    {
        Vector3 at;
        if (Time.unscaledTime > _restoreUntil || !_restorePositions.TryGetValue(pc.ActorNumber, out at)) return;
        pc.TeleportTo(at);
    }

    // ==================== Photon 回呼 ====================

    public override void OnPlayerLeftRoom(Player other)
    {
        PlayerSlotData data = other != null ? GetPlayerDataByActor(other.ActorNumber) : null;
        if (data == null || !gameStart || CurrentPhase == GamePhase.gameOver) return;
        if (other.IsInactive)
        {
            // 死訊尚未公開的人離線時不另外通知，避免洩漏他已經死亡
            if (_inactive.Add(other.ActorNumber) && data.IsAlive) GameEventBus.RaiseToast(data.NickName + " 失去連線，席位保留 " + ConnectionGuard.MatchPlayerTtl / 1000 + " 秒。", UiTheme.Amber);
            MasterCheckAllVoted();
            return;
        }
        VacateSeat(data);
    }

    /// <summary>載入途中離開的人不會再觸發離線回呼：開局的同時補上，席位不會變成沒有身體的活人。</summary>
    private void SweepAbsentSeats()
    {
        foreach (PlayerSlotData p in _playersBySlot)
        {
            Player owner = FindPlayerByActorNumber(p.ActorNumber);
            if (owner == null) VacateSeat(p);
            else if (owner.IsInactive) _inactive.Add(p.ActorNumber);
        }
    }

    /// <summary>確定不會回來的人：視同退場，並重新判定領袖、投票與勝負。</summary>
    private void VacateSeat(PlayerSlotData data)
    {
        _inactive.Remove(data.ActorNumber);
        _micOnSlots.Remove(data.SlotIndex);
        if (!data.IsAlive) return;

        data.IsAlive = false;
        data.IsExiled = false;
        data.CauseOfDeath = DeathCause.Disconnect;
        data.DeathAnnounced = InMeeting;
        _knownDead.Add(data.ActorNumber);
        GameEventBus.RaiseToast(data.NickName + " 已離開山莊（斷線）。", UiTheme.PaperDim);
        AppendSystemNotebookLog("【離開】" + data.NickName + " 已離開山莊。");
        HandleLeaderSuccession();
        GameEventBus.RaisePlayerDied(data, DeathCause.Disconnect);
        if (!IsHost) return;
        if (CurrentPhase == GamePhase.lastWords && data.ActorNumber == ExiledActorNumber) RpcEndLastWords();
        MasterCheckAllVoted();
        MasterEvaluateVictory();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (!_inactive.Remove(newPlayer.ActorNumber)) return;
        PlayerSlotData data = GetPlayerDataByActor(newPlayer.ActorNumber);
        if (data != null && data.IsAlive) GameEventBus.RaiseToast(data.NickName + " 重新連線了。", UiTheme.Good);
    }

    /// <summary>本機是房主而且仍在房間裡。離房的途中也可能短暫被指定為房主，這時不能再推動對局。</summary>
    private static bool IsHost
    {
        get { return PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient; }
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (!IsHost) return;
        if (_returning) StartCoroutine(ReturnToRoom()); // 前任房主在帶大家回等候廳的途中離線
        if (_gameOverTriggered) return;
        if (gameStart)
        {
            // 前任房主若已死亡而死訊尚未公開，這則提示會間接洩漏他的死亡
            if (!_playersBySlot.Exists(IsSilentlyGone)) GameEventBus.RaiseToast("已接管為山莊房主，對局繼續進行。", UiTheme.Amber);
            MasterResume();
            return;
        }
        if (_restoring) return; // 對局早已開始、自己正在還原：完成後才接手
        // 房主在載入途中離線：由新房主接手開局流程
        StopAllCoroutines();
        _building = false;
        if (_playersBySlot.Count > 0) StartCoroutine(ResumeLoading());
        else StartCoroutine(MatchDealt ? CatchUpIfLate() : WaitForAllPlayersLoadScene());
    }

    /// <summary>離線、已經死亡，而本地玩家還不知道死訊的人。</summary>
    private bool IsSilentlyGone(PlayerSlotData p)
    {
        if (p.IsAlive || _knownDead.Contains(p.ActorNumber)) return false;
        Player owner = FindPlayerByActorNumber(p.ActorNumber);
        return owner == null || owner.IsInactive;
    }

    /// <summary>身分是否已經發出：錯過開局的人不可以重新發牌。</summary>
    private static bool MatchDealt
    {
        get
        {
            object flow;
            return PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomPropKeys.Flow, out flow) && (flow as string) == RoomPropKeys.FlowDealt;
        }
    }

    /// <summary>接手成為房主：補上前任房主來不及做完的判定，對局不會停在原地。</summary>
    private void MasterResume()
    {
        if (!IsHost) return;
        if (PhaseDuration <= 0f) MasterEnterPhase(GamePhase.night, 1, -1); // 剛宣布開局就離線，第一夜還沒有開始
        MasterEvaluateVictory();
        MasterCheckAllVoted();
        if (CurrentPhase == GamePhase.vote && _voteTallyStarted && !playVoteAnimate) StartCoroutine(FinishOrphanedTally());
    }

    private IEnumerator ResumeLoading()
    {
        if (!MapBuilder.IsBuilt || GetLocalPlayerController() == null) yield return BuildMapAndSpawn(null);
        yield return WaitForAllPlayersInstantiate();
    }

    // ==================== 重新連線 ====================

    /// <summary>
    /// ConnectionGuard 重新加入同一房間後呼叫：向房主索取目前狀態。
    /// 若自己剛好成為房主而手上沒有名單，改向任何一位在場的人索取（每個客戶端都有完整狀態）。
    /// </summary>
    public void OnRejoined()
    {
        Player source = PhotonNetwork.MasterClient;
        if (PhotonNetwork.IsMasterClient && _playersBySlot.Count == 0)
        {
            source = null;
            foreach (Player p in PhotonNetwork.PlayerListOthers)
            {
                if (!p.IsInactive) source = p;
            }
        }
        if (source != null) photonView.RPC("RpcRequestSnapshot", source);
        else LeaveMissedMatch();
    }

    /// <summary>
    /// 在等候廳斷線、重新連線時對局已經開始的人，不會收到開局通知：主動向房主索取目前狀態。
    /// 正常開局時名單很快就會送到，不會發出任何請求。
    /// </summary>
    private IEnumerator CatchUpIfLate()
    {
        while (_playersBySlot.Count == 0)
        {
            yield return new WaitForSecondsRealtime(3f);
            if (_playersBySlot.Count == 0 && PhotonNetwork.InRoom) OnRejoined();
        }
    }

    /// <summary>房主已在自己離線時開局，名單裡沒有席位：回到大廳並說明原因。</summary>
    private static void LeaveMissedMatch()
    {
        SceneFlow.Notice = "對局已在你離線時開始，請選擇其他山莊。";
        ConnectionGuard.LeaveRoom();
    }

    [PunRPC]
    private void RpcRequestSnapshot(PhotonMessageInfo info)
    {
        if (info.Sender != null && _playersBySlot.Count > 0) photonView.RPC("RpcApplySnapshot", info.Sender, (object)BuildSnapshot());
    }

    private object[] BuildSnapshot()
    {
        int n = _playersBySlot.Count;
        int[] actors = new int[n], careers = new int[n], skins = new int[n], rooms = new int[n], causes = new int[n], dragged = new int[n], votes = new int[n];
        string[] names = new string[n];
        byte[] flags = new byte[n];
        float[] positions = new float[n * 2];
        for (int i = 0; i < n; i++)
        {
            PlayerSlotData p = _playersBySlot[i];
            PlayerController body = GetPlayerBodyByActor(p.ActorNumber);
            actors[i] = p.ActorNumber;
            careers[i] = (int)p.Career;
            skins[i] = p.SkinId;
            rooms[i] = p.RoomIndex;
            causes[i] = (int)p.CauseOfDeath;
            names[i] = p.NickName;
            dragged[i] = body != null ? body.DraggedByActorNumber : -1;
            votes[i] = _votesBySlot.ContainsKey(i) ? _votesBySlot[i] : -2;
            flags[i] = (byte)((p.IsAlive ? 1 : 0) | (p.IsExiled ? 2 : 0) | (p.IsWolfLeader ? 4 : 0) | (_inactive.Contains(p.ActorNumber) ? 8 : 0) |
                              (_outdoorActors.Contains(p.ActorNumber) ? 16 : 0) | (_skipDiscussionVoters.Contains(i) ? 32 : 0) | (p.DeathAnnounced ? 64 : 0));
            Vector3 last;
            Vector3 at = body != null ? body.transform.position : _lastPositions.TryGetValue(p.ActorNumber, out last) ? last : GetRoomSpawnPosition(p.RoomIndex);
            positions[i * 2] = at.x;
            positions[i * 2 + 1] = at.y;
        }
        byte[] doors = new byte[_allDoors.Length];
        for (int i = 0; i < doors.Length; i++)
        {
            DoorBehaviors d = _allDoors[i];
            doors[i] = (byte)((d.whetherOpen ? 1 : 0) | (d.whetherLock ? 2 : 0) | (d.wasBrokenByWolf ? 4 : 0));
        }
        int[] pcs = new int[_allComputers.Length * 3];
        for (int i = 0; i < _allComputers.Length; i++)
        {
            pcs[i * 3] = _allComputers[i].mode;
            pcs[i * 3 + 1] = _allComputers[i].connectedKey;
            pcs[i * 3 + 2] = _allComputers[i].skinMode;
        }
        return new object[]
        {
            gameStart, (int)CurrentPhase, CurrentDay, PhaseStartServerTime, PhaseDuration, ExiledActorNumber, WolfTeamUsedBreakTonight, _voteTallyStarted,
            ActiveMapSeed, _timingPreset, (int)ActiveMapLayout,
            actors, careers, skins, rooms, names, flags, causes, positions, dragged, votes, doors, pcs,
            _winner, _winReason
        };
    }

    [PunRPC]
    private void RpcApplySnapshot(object[] s)
    {
        StartCoroutine(ApplySnapshot(s));
    }

    private IEnumerator ApplySnapshot(object[] s)
    {
        bool started = (bool)s[0];
        GamePhase phase = (GamePhase)(int)s[1];
        int[] actors = (int[])s[11], causes = (int[])s[17], dragged = (int[])s[19], votes = (int[])s[20];
        byte[] flags = (byte[])s[16];
        float[] positions = (float[])s[18];
        bool wasAlive = isPlayerAlive;
        bool firstTime = _playersBySlot.Count == 0;
        bool turned = phase != CurrentPhase || (int)s[2] != CurrentDay; // 離線期間換過階段
        _restoring = started;

        if (firstTime) FillRoster(actors, (int[])s[12], (int[])s[13], (int[])s[14], (string[])s[15]);
        if (LocalActorNumber <= 0)
        {
            LeaveMissedMatch();
            yield break;
        }
        _inactive.Clear();
        _outdoorActors.Clear();
        _skipDiscussionVoters.Clear();
        _votesBySlot.Clear();
        _restorePositions.Clear();
        for (int i = 0; i < actors.Length && i < _playersBySlot.Count; i++)
        {
            PlayerSlotData p = _playersBySlot[i];
            p.IsAlive = (flags[i] & 1) != 0;
            p.IsExiled = (flags[i] & 2) != 0;
            p.IsWolfLeader = (flags[i] & 4) != 0;
            p.CauseOfDeath = (DeathCause)causes[i];
            if ((flags[i] & 8) != 0 && p.ActorNumber != LocalActorNumber) _inactive.Add(p.ActorNumber);
            if ((flags[i] & 16) != 0) _outdoorActors.Add(p.ActorNumber);
            if ((flags[i] & 32) != 0) _skipDiscussionVoters.Add(i);
            p.DeathAnnounced = (flags[i] & 64) != 0;
            if (p.DeathAnnounced) _knownDead.Add(p.ActorNumber);
            if (votes[i] != -2) _votesBySlot[i] = votes[i];
            // 還沒開局時房主可能也還沒建好地圖，快照裡的位置不可靠：不還原，各自在自己的客房生成
            if (started) _restorePositions[p.ActorNumber] = new Vector3(positions[i * 2], positions[i * 2 + 1], 0f);
        }
        _restoreUntil = Time.unscaledTime + 8f;
        CurrentPhase = phase;
        CurrentDay = (int)s[2];
        PhaseStartServerTime = (double)s[3];
        PhaseDuration = (float)s[4];
        ExiledActorNumber = (int)s[5];
        WolfTeamUsedBreakTonight = (bool)s[6];
        _voteTallyStarted = (bool)s[7];
        _phaseTransitionTriggered = false;
        IsDayTime = phase != GamePhase.night;
        if (InMeeting) AnnounceDeaths();
        PlayerSlotData me = GetLocalPlayerData();
        isPlayerAlive = me != null && me.IsAlive;

        if (firstTime || !MapBuilder.IsBuilt)
        {
            ActiveMapSeed = (int)s[8];
            _timingPreset = (int)s[9];
            ActiveTimings = PhaseTimingConfig.FromPreset((TimingPreset)_timingPreset);
            ActiveMapLayout = (MapLayoutMode)(int)s[10];
            yield return BuildMapAndSpawn(started && me != null ? (Vector3?)_restorePositions[LocalActorNumber] : null);
        }
        ApplyDoorsAndComputers((byte[])s[21], (int[])s[22]);
        if (!started) yield break;
        if (!gameStart)
        {
            BeginLocalMatch();
            LoadingScreen.Hide();
        }

        // 等待伺服器重播的角色物件出現，並把所有人放回正確位置
        float until = Time.unscaledTime + 3f;
        while (Time.unscaledTime < until && GetLocalPlayerController() == null) yield return null;
        foreach (PlayerSlotData p in _playersBySlot)
        {
            PlayerController body = GetPlayerBodyByActor(p.ActorNumber);
            if (body == null)
            {
                if (!p.IsAlive && p.CauseOfDeath != DeathCause.Disconnect) PlayerController.CreateStandIn(p, _restorePositions[p.ActorNumber]);
                continue;
            }
            if (!p.IsAlive && body.IsAlive) body.MarkDead(p.CauseOfDeath, true);
            body.TeleportTo(_restorePositions[p.ActorNumber]);
            body.SetDraggedBy(dragged[p.SlotIndex]);
            PlayerController dragger = GetPlayerBodyByActor(dragged[p.SlotIndex]);
            if (dragger != null) dragger.SetDraggingCorpse(p.ActorNumber);
        }

        if (phase == GamePhase.gameOver)
        {
            if (!_gameOverTriggered) RpcGameOver((int)s[23], (string)s[24]);
            yield break;
        }
        EnsureSkill();
        if (turned && Skill != null)
        {
            // 補上離線期間錯過的晝夜交替，每晚重置的能力才會恢復
            if (phase == GamePhase.night) Skill.OnNightStart();
            else Skill.OnDayStart();
        }
        RestorePhaseUi();
        if (me != null && !me.IsAlive)
        {
            if (wasAlive) EnterDeadMode(me.CauseOfDeath, false);
            else if (GetLocalGhostController() == null) StartCoroutine(SpawnGhost(0.2f));
        }
        RefreshPhasePresentation(true);
        Hud.Refresh();
        MasterResume();
    }

    private void ApplyDoorsAndComputers(byte[] doors, int[] pcs)
    {
        for (int i = 0; i < doors.Length && i < _allDoors.Length; i++)
        {
            _allDoors[i].RestoreBrokenMark((doors[i] & 4) != 0);
            _allDoors[i].SetDoorStateImmediate((doors[i] & 1) != 0, (doors[i] & 2) != 0);
        }
        for (int i = 0; i < _allComputers.Length && i * 3 + 2 < pcs.Length; i++)
        {
            ComputerBehavior pc = _allComputers[i];
            if (pcs[i * 3] == 0 && pc.mode != 0) pc.ResetDailyConnection();
            pc.mode = pcs[i * 3];
            pc.connectedKey = pcs[i * 3 + 1];
            pc.skinMode = pcs[i * 3 + 2];
        }
    }

    private void RestorePhaseUi()
    {
        if (CurrentPhase != GamePhase.lastWords) Hud.CloseLastWords();
        switch (CurrentPhase)
        {
            case GamePhase.discussion:
                Board.EnterDiscussionMode();
                break;
            case GamePhase.vote:
                Board.EnterVotingMode();
                foreach (int slot in _votesBySlot.Keys) Board.MarkPlayerVoted(slot, true);
                break;
            case GamePhase.lastWords:
                Board.CloseVotePanel();
                Hud.ShowLastWords(GetPlayerDataByActor(ExiledActorNumber), ExiledActorNumber == LocalActorNumber);
                break;
            default:
                Board.CloseVotePanel();
                break;
        }
    }
}
