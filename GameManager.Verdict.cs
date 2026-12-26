using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

// 投票、遺言、死亡、狼人領袖繼承、勝負判定與返回等候廳。
public partial class GameManager
{
    private readonly Dictionary<int, int> _votesBySlot = new Dictionary<int, int>(); // voterSlot -> targetSlot（-1 = 棄票）
    private readonly HashSet<int> _skipDiscussionVoters = new HashSet<int>();
    private bool _voteTallyStarted;
    private bool _gameOverTriggered;
    private bool _returning;
    private int _winner;
    private string _winReason = string.Empty;
    private const float ShakeRadius = 7f;

    public bool HasVoted(int slot) { return _votesBySlot.ContainsKey(slot); }
    public bool HasSkipVote(int slot) { return _skipDiscussionVoters.Contains(slot); }
    public bool HasLocalSkipVote { get { return _skipDiscussionVoters.Contains(LocalSlotIndex); } }
    public int SkipVoteCount { get { return _skipDiscussionVoters.Count; } }
    public int SkipVoteNeeded { get { return Mathf.Max(1, AlivePeopleCount() / 2 + 1); } }

    // ==================== 討論提前結束 ====================

    public void RequestSkipDiscussion()
    {
        if (CurrentPhase != GamePhase.discussion || !isPlayerAlive || HasLocalSkipVote) return;
        photonView.RPC("RpcRequestSkipDiscussion", RpcTarget.All, LocalSlotIndex);
    }

    [PunRPC]
    private void RpcRequestSkipDiscussion(int voterSlot)
    {
        PlayerSlotData voter = GetPlayerDataBySlot(voterSlot);
        if (CurrentPhase != GamePhase.discussion || voter == null || !voter.IsAlive || !_skipDiscussionVoters.Add(voterSlot)) return;
        int needed = SkipVoteNeeded;
        GameEventBus.RaiseToast("已有 " + _skipDiscussionVoters.Count + "/" + needed + " 人同意提前進入投票", UiTheme.Amber);
        Board.RefreshControls();
        if (PhotonNetwork.IsMasterClient && _skipDiscussionVoters.Count >= needed && !_phaseTransitionTriggered)
        {
            _phaseTransitionTriggered = true;
            MasterEnterPhase(GamePhase.vote, CurrentDay, -1);
        }
    }

    // ==================== 遺言 ====================

    public bool CanEndLastWords
    {
        get { return CurrentPhase == GamePhase.lastWords && (LocalActorNumber == ExiledActorNumber || PhotonNetwork.IsMasterClient); }
    }

    public void RequestEndLastWords()
    {
        if (CanEndLastWords) photonView.RPC("RpcEndLastWords", RpcTarget.MasterClient);
    }

    [PunRPC]
    private void RpcEndLastWords()
    {
        if (!PhotonNetwork.IsMasterClient || CurrentPhase != GamePhase.lastWords || _phaseTransitionTriggered) return;
        _phaseTransitionTriggered = true;
        MasterEnterPhase(GamePhase.night, CurrentDay + 1, ExiledActorNumber);
    }

    // ==================== 投票 ====================

    /// <summary>送出投票（0..N-1 為玩家格位，-1 為棄票）；每人一票，送出後不可更改。</summary>
    public void SubmitVote(int targetSlotIndex)
    {
        if (CurrentPhase != GamePhase.vote || !isPlayerAlive || _voteTallyStarted || HasVoted(LocalSlotIndex)) return;
        photonView.RPC("RpcCastVote", RpcTarget.All, LocalSlotIndex, targetSlotIndex);
    }

    [PunRPC]
    private void RpcCastVote(int voterSlotIndex, int targetSlotIndex)
    {
        if (CurrentPhase != GamePhase.vote || _voteTallyStarted || _votesBySlot.ContainsKey(voterSlotIndex)) return;
        PlayerSlotData voter = GetPlayerDataBySlot(voterSlotIndex);
        if (voter == null || !voter.IsAlive) return;
        _votesBySlot[voterSlotIndex] = targetSlotIndex;
        Board.MarkPlayerVoted(voterSlotIndex);
        MasterCheckAllVoted();
    }

    private void MasterCheckAllVoted()
    {
        if (!IsHost || CurrentPhase != GamePhase.vote || _voteTallyStarted) return;
        foreach (PlayerSlotData p in _playersBySlot)
        {
            if (p.IsAlive && !_votesBySlot.ContainsKey(p.SlotIndex) && !_inactive.Contains(p.ActorNumber)) return;
        }
        MasterTriggerVoteTally();
    }

    private void MasterTriggerVoteTally()
    {
        if (!IsHost || _voteTallyStarted) return;
        // 打包投票結果，所有客戶端播放同一場開票
        int[] packed = new int[_playersBySlot.Count];
        for (int i = 0; i < packed.Length; i++) packed[i] = _votesBySlot.ContainsKey(i) ? _votesBySlot[i] : -1;
        photonView.RPC("RpcPlayVoteTally", RpcTarget.All, packed);
    }

    [PunRPC]
    private void RpcPlayVoteTally(int[] packedVotes)
    {
        if (_voteTallyStarted) return;
        _voteTallyStarted = true;
        playVoteAnimate = true;
        _votesBySlot.Clear();
        for (int i = 0; i < packedVotes.Length && i < _playersBySlot.Count; i++)
        {
            if (_playersBySlot[i].IsAlive) _votesBySlot[i] = packedVotes[i];
        }
        StartCoroutine(PlayVoteTallyRoutine());
    }

    private IEnumerator PlayVoteTallyRoutine()
    {
        VoteResolution res = GameRules.ResolveVotes(_votesBySlot, _playersBySlot.Count);
        yield return Board.PlayVoteResultAnimation(new Dictionary<int, int>(_votesBySlot), res);

        PlayerSlotData exiled = res.HasExiled ? GetPlayerDataBySlot(res.ExiledSlotIndex) : null;
        string msg = exiled != null
            ? exiled.NickName + " 以最高票（" + res.MaxVotes + " 票）被決定放逐！"
            : res.IsTie ? "最高票平手，本輪無人被放逐！" : "無人得票，本輪無人被放逐！";
        AppendSystemNotebookLog("【投票結果】" + msg);
        yield return new WaitForSeconds(2.4f);
        playVoteAnimate = false;
        MasterCloseVote(res);
    }

    /// <summary>前任房主在開票途中離線，而本機沒有正在播放的開票：依已封存的選票宣布結果。</summary>
    private IEnumerator FinishOrphanedTally()
    {
        yield return new WaitForSecondsRealtime(4f); // 其他人可能還在看開票
        if (!playVoteAnimate) MasterCloseVote(GameRules.ResolveVotes(_votesBySlot, _playersBySlot.Count));
    }

    /// <summary>依開票結果進入遺言或夜晚；被選中的人若在開票途中離開了山莊，就直接入夜。</summary>
    private void MasterCloseVote(VoteResolution res)
    {
        if (!PhotonNetwork.IsMasterClient || CurrentPhase != GamePhase.vote) return;
        PlayerSlotData exiled = res.HasExiled ? GetPlayerDataBySlot(res.ExiledSlotIndex) : null;
        if (exiled != null && exiled.IsAlive) MasterEnterPhase(GamePhase.lastWords, CurrentDay, exiled.ActorNumber);
        else MasterEnterPhase(GamePhase.night, CurrentDay + 1, -1);
    }

    // ==================== 死亡 ====================

    public void CallRpcKillPlayer(int killerActorNumber, int victimActorNumber, int causeInt)
    {
        photonView.RPC("RpcKillPlayer", RpcTarget.All, killerActorNumber, victimActorNumber, causeInt);
    }

    [PunRPC]
    private void RpcKillPlayer(int killerActorNumber, int victimActorNumber, int causeInt)
    {
        PlayerSlotData victim = GetPlayerDataByActor(victimActorNumber);
        if (victim == null || !victim.IsAlive || _gameOverTriggered) return;

        DeathCause cause = (DeathCause)causeInt;
        victim.IsAlive = false;
        victim.IsExiled = false;
        victim.CauseOfDeath = cause;

        PlayerController body = GetPlayerBodyByActor(victimActorNumber);
        PlayerController killer = killerActorNumber > 0 ? GetPlayerBodyByActor(killerActorNumber) : null;
        PlayDeathEffects(cause, body, killer);
        if (cause == DeathCause.ExileFreeze)
        {
            _knownDead.Add(victimActorNumber);
            GameEventBus.RaiseToast(victim.NickName + " 在暴風雪的大門外凍死了！", UiTheme.Ice);
            AppendSystemNotebookLog("【凍死噩耗】" + victim.NickName + " 未能在天亮前回到山莊，已凍死在大門外。");
        }

        if (body != null)
        {
            // 若受害者正拖著別人的屍體，先放下
            if (body.IsDraggingCorpse)
            {
                PlayerController dragged = GetPlayerBodyByActor(body.DraggingCorpseActorNumber);
                if (dragged != null) dragged.DropAt(dragged.transform.position);
                body.SetDraggingCorpse(-1);
            }
            body.MarkDead(cause);
        }
        HandleLeaderSuccession();

        if (victimActorNumber == LocalActorNumber) EnterDeadMode(cause, false);
        GameEventBus.RaisePlayerDied(victim, cause);
        if (PhotonNetwork.IsMasterClient) MasterEvaluateVictory();
    }

    /// <summary>死亡瞬間的演出。看不見的地方只聽得到聲音，不繪製任何畫面，鏡頭也不會震動。</summary>
    private void PlayDeathEffects(DeathCause cause, PlayerController body, PlayerController killer)
    {
        if (body == null) return;
        Vector3 at = body.transform.position;
        bool seen = body.Visibility != EntityVisibility.Hidden;
        bool mine = body.IsLocal || (killer != null && killer.IsLocal);
        switch (cause)
        {
            case DeathCause.WolfKill:
                if (killer != null) killer.PlayWolfTransformFlash(at, 1.4f);
                Sfx.PlayFar("wolf_transform", at, 1.2f, 0.9f);
                Sfx.PlayFar("wolf_slash", at, 1.2f, 0.9f);
                if (seen)
                {
                    WorldFx.Play("claw", at + new Vector3(0f, 0.7f, 0f), 0.05f, 60);
                    WorldFx.Play("blood", at + new Vector3(0f, 0.5f, 0f), 0.06f, 50);
                }
                break;
            case DeathCause.HunterShot:
                if (killer != null) killer.PlayHunterRevealFlash(at, 1.6f);
                Sfx.PlayFar("gunshot", at, 2f, 1f);
                if (seen) WorldFx.Play("blood", at + new Vector3(0f, 0.6f, 0f), 0.06f, 50);
                break;
            case DeathCause.ExileFreeze:
                Sfx.Play("freeze", 0.6f); // 噩耗會公告給所有人，聲音也是
                if (seen) WorldFx.Burst(at + new Vector3(0f, 0.5f, 0f), "flake", 12, 1.3f, 0.9f, 2f);
                break;
        }
        CameraFollow2D cam = CameraFollow2D.Instance;
        bool near = seen && cam != null && ((Vector2)(at - cam.transform.position)).sqrMagnitude < ShakeRadius * ShakeRadius;
        if (cam != null && (mine || near)) cam.Shake(mine ? 5f : 2f, 0.28f);
    }

    /// <summary>原領袖陣亡或離線時，由下一位存活狼人繼承破門能力。</summary>
    private void HandleLeaderSuccession()
    {
        PlayerSlotData prev = _playersBySlot.Find(p => p.IsWolfLeader);
        int before = prev != null ? prev.ActorNumber : -1;
        int now = GameRules.EnsureWolfLeader(_playersBySlot);
        if (now <= 0 || now == before) return;
        GameEventBus.RaiseWolfLeaderChanged(now);
        if (now != LocalActorNumber || !gameStart) return;
        GameEventBus.RaiseToast("原狼人領袖已陣亡！你已繼承【狼人領袖】的每晚破門能力！", UiTheme.Danger);
        AppendSystemNotebookLog("【狼人繼承】你已成為新的狼人領袖，獲得每晚一次的破門能力！");
    }

    /// <summary>本地玩家轉為幽靈。restoring = 重新連線後還原，不播放死亡畫面。</summary>
    private void EnterDeadMode(DeathCause cause, bool restoring)
    {
        isPlayerAlive = false;
        CancelActiveProgressBar();
        RemoveSkill();
        Interaction.CloseAll();
        PlayerController body = GetLocalPlayerController();
        if (body != null) body.ClearMovementLocks();
        foreach (GhostController g in _ghostsByActor.Values)
        {
            if (g != null) g.RefreshVisibility();
        }
        RefreshPhasePresentation(restoring);
        if (CurrentPhase == GamePhase.discussion || CurrentPhase == GamePhase.vote) Board.RefreshControls();
        if (!restoring) Hud.ShowDeath(cause);
        StartCoroutine(SpawnGhost(restoring ? 0.1f : 1.5f));
    }

    private IEnumerator SpawnGhost(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (!PhotonNetwork.InRoom || GetLocalGhostController() != null || CurrentPhase == GamePhase.gameOver) yield break;
        PlayerController body = GetLocalPlayerController();
        Vector3 at = body != null ? body.transform.position : GetLobbySeatPosition(LocalSlotIndex);
        GhostController.Spawn(at, LocalSkinId);
    }

    // ==================== 勝負 ====================

    private void MasterEvaluateVictory()
    {
        if (!IsHost || _gameOverTriggered) return;
        VictoryResult res = GameRules.EvaluateVictory(_playersBySlot, CurrentDay, CurrentPhase);
        if (res.HasWinner) photonView.RPC("RpcGameOver", RpcTarget.All, (int)res.Winner, res.Reason);
    }

    [PunRPC]
    private void RpcGameOver(int winnerFactionInt, string reason)
    {
        if (_gameOverTriggered) return;
        FlushPendingPhase();
        _gameOverTriggered = true;
        _winner = winnerFactionInt;
        _winReason = reason;
        CurrentPhase = GamePhase.gameOver;
        CancelActiveProgressBar();
        Interaction.CloseAll();
        RemoveSkill();
        StartCoroutine(GameOverRoutine());
    }

    /// <summary>先讓玩家看清楚最後一刻，再以圓形收束轉入結局畫面。</summary>
    private IEnumerator GameOverRoutine()
    {
        PlayerController body = GetLocalPlayerController();
        if (body != null) body.AddMovementLock("game_over");
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.Duck(0.15f, 1.2f);
        yield return new WaitForSecondsRealtime(playVoteAnimate ? 0.4f : 1.4f);
        ScreenFx.SetCenter(new Vector2(0.5f, 0.52f));
        ScreenFx.Cover(Wipe.Iris, 0.5f);
        yield return new WaitForSecondsRealtime(0.62f);
        Board.CloseVotePanel();
        Hud.CloseLastWords();
        RefreshPhasePresentation(true);
        VictoryResult res = new VictoryResult { HasWinner = true, Winner = (Faction)_winner, Reason = _winReason };
        Hud.ShowGameOver(res);
        GameEventBus.RaiseGameOver(res);
        yield return null;
        ScreenFx.Reveal(Wipe.Iris, 0.5f);
    }

    /// <summary>房主：全員回到等候廳再來一局。</summary>
    public void RequestPlayAgain()
    {
        if (PhotonNetwork.IsMasterClient && CurrentPhase == GamePhase.gameOver) photonView.RPC("RpcReturnToRoom", RpcTarget.All);
    }

    [PunRPC]
    private void RpcReturnToRoom()
    {
        _returning = true;
        LoadingScreen.Show("雪停之前", "大家回到壁爐前");
        List<Traveller> list = new List<Traveller>();
        foreach (Player p in PhotonNetwork.PlayerList) list.Add(new Traveller { Skin = Mathf.Max(1, PlayerSkins.Of(p)) });
        LoadingScreen.SetTravellers(list);
        if (PhotonNetwork.IsMasterClient) StartCoroutine(ReturnToRoom());
    }

    private static IEnumerator ReturnToRoom()
    {
        yield return new WaitForSecondsRealtime(0.7f);
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) yield break;
        // 清除本局所有網路物件的快取，之後加入的人不會收到上一局的角色
        PhotonNetwork.DestroyAll();
        PhotonNetwork.LoadLevel(SceneFlow.Room);
    }

    public void RequestReturnToLobby()
    {
        ConnectionGuard.LeaveRoom();
    }
}
