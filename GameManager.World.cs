using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

// 門、電腦、屍體搬運、聊天、麥克風狀態與讀條。
public partial class GameManager
{
    public const int MaxChatLength = 200;

    private Coroutine _activeProgressRoutine;
    private Action _progressEnded;
    private readonly HashSet<int> _micOnSlots = new HashSet<int>();
    private readonly HashSet<int> _knownPack = new HashSet<int>();

    // ==================== 工程師與電腦 ====================

    private void ResetAllComputers()
    {
        foreach (ComputerBehavior pc in _allComputers)
        {
            if (pc != null) pc.ResetDailyConnection();
        }
    }

    public void CallRpcEngineerConnected(int targetRoomIndex, int engineerRoomIndex)
    {
        if (!GameRules.CanEngineerConnectToRoom(engineerRoomIndex, targetRoomIndex, _allComputers.Length))
        {
            GameEventBus.RaiseToast("無法連線至自己的客房電腦！", UiTheme.Danger);
            return;
        }
        photonView.RPC("RpcEngineerConnected", RpcTarget.All, targetRoomIndex, engineerRoomIndex);
    }

    [PunRPC]
    private void RpcEngineerConnected(int targetRoomIndex, int engineerRoomIndex)
    {
        ComputerBehavior client = GetComputer(targetRoomIndex), engineer = GetComputer(engineerRoomIndex);
        if (client == null || engineer == null) return;
        client.SetConnected(engineerRoomIndex);
        engineer.SetConnected(targetRoomIndex);

        PlayerController me = GetLocalPlayerController();
        if (me != null && me.IsAlive && me.IsInsideRoom && me.CurrentRoomIndex == targetRoomIndex)
        {
            GameEventBus.RaiseToast("本房電腦收到來自神祕工程師的連線請求！", UiTheme.Teal);
        }
    }

    private ComputerBehavior GetComputer(int key)
    {
        return key >= 0 && key < _allComputers.Length ? _allComputers[key] : null;
    }

    public void CallRpcSendMsg(string msg, int targetComputerKey, int senderComputerKey)
    {
        photonView.RPC("RpcSendMsg", RpcTarget.All, msg, targetComputerKey, senderComputerKey);
    }

    [PunRPC]
    private void RpcSendMsg(string msg, int targetComputerKey, int senderComputerKey)
    {
        ComputerBehavior target = GetComputer(targetComputerKey), sender = GetComputer(senderComputerKey);
        if (target == null || sender == null) return;
        target.ReceiveMessage(msg, senderComputerKey);
        sender.AppendOwnSentMessage(msg);
    }

    public void CallRpcPcSwitchStatus(int computerKey, int computerSkin)
    {
        photonView.RPC("RpcPcSwitchStatus", RpcTarget.All, computerKey, computerSkin);
    }

    [PunRPC]
    private void RpcPcSwitchStatus(int computerKey, int computerSkin)
    {
        ComputerBehavior pc = GetComputer(computerKey);
        if (pc != null) pc.skinMode = computerSkin;
    }

    // ==================== 門 ====================

    public void CallRpcDoorSwitchStatus(int doorKey, bool whetherOpen)
    {
        photonView.RPC("RpcDoorSwitchStatus", RpcTarget.All, doorKey, whetherOpen);
    }

    [PunRPC]
    private void RpcDoorSwitchStatus(int doorKey, bool whetherOpen)
    {
        DoorBehaviors door = GetDoorByKey(doorKey);
        if (door != null) door.ApplyOpenState(whetherOpen);
    }

    public void CallRpcDoorSwitchLock(int doorKey, bool whetherLock)
    {
        photonView.RPC("RpcDoorSwitchLock", RpcTarget.All, doorKey, whetherLock);
    }

    [PunRPC]
    private void RpcDoorSwitchLock(int doorKey, bool whetherLock)
    {
        DoorBehaviors door = GetDoorByKey(doorKey);
        if (door != null) door.ApplyLockState(whetherLock);
    }

    public void CallRpcWolfBreakDoor(int doorKey)
    {
        photonView.RPC("RpcWolfBreakDoor", RpcTarget.All, doorKey);
    }

    [PunRPC]
    private void RpcWolfBreakDoor(int doorKey)
    {
        WolfTeamUsedBreakTonight = true;
        DoorBehaviors door = GetDoorByKey(doorKey);
        if (door == null) return;
        door.ApplyBrokenByWolf();
        PlayerController me = GetLocalPlayerController();
        CameraFollow2D cam = CameraFollow2D.Instance;
        if (me != null && cam != null && door.DistanceTo(me.transform.position) < 5f) cam.Shake(5f, 0.35f);
    }

    public void CallRpcRingTheBell(int doorKey, int ringerActorNumber)
    {
        photonView.RPC("RpcRingTheBell", RpcTarget.All, doorKey, ringerActorNumber);
    }

    [PunRPC]
    private void RpcRingTheBell(int doorKey, int ringerActorNumber)
    {
        DoorBehaviors door = GetDoorByKey(doorKey);
        if (door == null) return;
        PlayerSlotData ringer = GetPlayerDataByActor(ringerActorNumber);
        string ringerName = ringer != null ? ringer.NickName : "玩家#" + ringerActorNumber;
        door.OnBellRung(ringerActorNumber, ringerName);

        // 本地玩家正在這間房裡：直接通知是誰敲門
        PlayerController me = GetLocalPlayerController();
        if (me == null || !me.IsAlive || !me.IsInsideRoom || me.CurrentRoomIndex != door.roomIndex) return;
        string info = "【敲門通知】" + ringerName + " 正在敲你的房門！";
        GameEventBus.RaiseToast(info, UiTheme.Amber);
        AppendSystemNotebookLog(info);
    }

    // ==================== 室內外狀態 ====================

    public void NotifyLocalOutdoorState(bool isOutside)
    {
        SetOutdoor(LocalActorNumber, isOutside);
        if (PhotonNetwork.InRoom) photonView.RPC("RpcSyncOutdoorState", RpcTarget.Others, LocalActorNumber, isOutside);
    }

    [PunRPC]
    private void RpcSyncOutdoorState(int actorNumber, bool isOutside)
    {
        SetOutdoor(actorNumber, isOutside);
    }

    private void SetOutdoor(int actorNumber, bool isOutside)
    {
        if (isOutside) _outdoorActors.Add(actorNumber);
        else _outdoorActors.Remove(actorNumber);
    }

    // ==================== 屍體 ====================

    /// <summary>最近的屍體：需在互動半徑內且位於同一空間（不隔牆）。</summary>
    public PlayerController FindNearestCorpse(PlayerController me, bool excludeDragged)
    {
        PlayerController best = null;
        float bestDist = GameConfig.CorpseInteractRadius;
        foreach (PlayerController body in _bodiesByActor.Values)
        {
            if (body == null || body.IsAlive || body.IsLocal) continue;
            if (body.CurrentRoomIndex != me.CurrentRoomIndex || body.IsOutsideLodge != me.IsOutsideLodge) continue;
            if (excludeDragged && body.IsBeingDragged) continue;
            float d = Vector2.Distance(me.transform.position, body.transform.position);
            if (d > bestDist) continue;
            bestDist = d;
            best = body;
        }
        return best;
    }

    public void CallRpcSetCorpseDrag(int corpseActorNumber, int draggerActorNumber, Vector3 position)
    {
        photonView.RPC("RpcSetCorpseDrag", RpcTarget.All, corpseActorNumber, draggerActorNumber, (Vector2)position);
    }

    [PunRPC]
    private void RpcSetCorpseDrag(int corpseActorNumber, int draggerActorNumber, Vector2 position)
    {
        PlayerController corpse = GetPlayerBodyByActor(corpseActorNumber);
        if (corpse == null || corpse.IsAlive) return;
        // 釋放舊拖曳者
        if (corpse.DraggedByActorNumber > 0)
        {
            PlayerController old = GetPlayerBodyByActor(corpse.DraggedByActorNumber);
            if (old != null && old.DraggingCorpseActorNumber == corpseActorNumber) old.SetDraggingCorpse(-1);
        }
        PlayerController dragger = draggerActorNumber > 0 ? GetPlayerBodyByActor(draggerActorNumber) : null;
        if (dragger == null || !dragger.IsAlive)
        {
            corpse.DropAt(position);
            return;
        }
        corpse.SetDraggedBy(draggerActorNumber);
        dragger.SetDraggingCorpse(corpseActorNumber);
        if (dragger.Visibility != EntityVisibility.Hidden) Sfx.PlayAt("drag", dragger.transform.position, 5f, 0.6f);
    }

    // ==================== 聊天 ====================

    private static string Clip(string message)
    {
        message = message == null ? string.Empty : message.Trim();
        return message.Length > MaxChatLength ? message.Substring(0, MaxChatLength) : message;
    }

    /// <summary>會議頻道：遺言階段僅被放逐者可發言；陣亡者的訊息自動轉往幽靈頻道。</summary>
    public void SendDiscussionChat(string message)
    {
        message = Clip(message);
        PlayerSlotData me = GetLocalPlayerData();
        if (message.Length == 0 || me == null) return;
        if (!me.IsAlive && CurrentPhase != GamePhase.gameOver)
        {
            SendGhostChat(message);
            return;
        }
        if (CurrentPhase == GamePhase.lastWords && LocalActorNumber != ExiledActorNumber) return;
        photonView.RPC("RpcDiscussionChat", RpcTarget.All, LocalActorNumber, message);
    }

    [PunRPC]
    private void RpcDiscussionChat(int senderActor, string message)
    {
        RaiseChat(ChatChannel.Discussion, senderActor, message);
    }

    public void SendWolfNightChat(string message)
    {
        message = Clip(message);
        PlayerSlotData me = GetLocalPlayerData();
        if (message.Length == 0 || me == null || !me.IsAlive || !me.IsWolf || CurrentPhase != GamePhase.night) return;
        photonView.RPC("RpcWolfNightChat", RpcTarget.All, LocalActorNumber, message);
    }

    [PunRPC]
    private void RpcWolfNightChat(int senderActor, string message)
    {
        // 僅存活狼人與幽靈看得到狼人夜晚頻道
        PlayerSlotData me = GetLocalPlayerData();
        if (me == null || (me.IsAlive && !me.IsWolf)) return;
        _knownPack.Add(senderActor);
        RaiseChat(ChatChannel.Wolf, senderActor, message);
    }

    /// <summary>
    /// 是否已經認出這位狼同伴。開局不會公布狼群名單，
    /// 對方在夜晚的狼群頻道發過訊息或開過麥克風之後，名牌才會標上狼掌。
    /// </summary>
    public bool IsKnownPackmate(PlayerSlotData p)
    {
        PlayerSlotData me = GetLocalPlayerData();
        return p != null && me != null && me.IsWolf && p.IsWolf && p.ActorNumber != me.ActorNumber && _knownPack.Contains(p.ActorNumber);
    }

    public void SendGhostChat(string message)
    {
        message = Clip(message);
        PlayerSlotData me = GetLocalPlayerData();
        if (message.Length == 0 || me == null || me.IsAlive) return;
        photonView.RPC("RpcGhostChat", RpcTarget.All, LocalActorNumber, message);
    }

    [PunRPC]
    private void RpcGhostChat(int senderActor, string message)
    {
        PlayerSlotData me = GetLocalPlayerData();
        if (me != null && !me.IsAlive) RaiseChat(ChatChannel.Ghost, senderActor, message);
    }

    private void RaiseChat(ChatChannel channel, int actor, string message)
    {
        PlayerSlotData sender = GetPlayerDataByActor(actor);
        if (sender == null) return;
        GameEventBus.RaiseChat(new ChatLine
        {
            Channel = channel,
            Actor = actor,
            Sender = sender.NickName,
            Text = message,
            IsLocal = actor == LocalActorNumber
        });
    }

    // ==================== 麥克風狀態 ====================

    public void BroadcastLocalMicState(bool speaking)
    {
        if (PhotonNetwork.InRoom && gameStart) photonView.RPC("RpcSyncMicState", RpcTarget.All, LocalSlotIndex, speaking);
    }

    [PunRPC]
    private void RpcSyncMicState(int slotIndex, bool speaking)
    {
        if (speaking) _micOnSlots.Add(slotIndex);
        else _micOnSlots.Remove(slotIndex);
        PlayerSlotData speaker = GetPlayerDataBySlot(slotIndex);
        if (CurrentPhase == GamePhase.night && IsMicVisible(speaker)) _knownPack.Add(speaker.ActorNumber);
        GameEventBus.RaisePlayerMicChanged(slotIndex, speaking);
    }

    /// <summary>
    /// 是否應該對本地玩家顯示某人的麥克風圖示：只有聽得到對方頻道的人才看得到，
    /// 夜晚的狼人語音與幽靈語音不會透過圖示洩漏身分。
    /// </summary>
    public bool IsMicVisible(PlayerSlotData p)
    {
        if (p == null || !_micOnSlots.Contains(p.SlotIndex)) return false;
        PlayerSlotData me = GetLocalPlayerData();
        if (me == null) return false;
        if (!me.IsAlive || CurrentPhase == GamePhase.gameOver) return true;
        if (!p.IsAlive) return false;
        if (CurrentPhase == GamePhase.night) return me.IsWolf && p.IsWolf;
        return CurrentPhase != GamePhase.day;
    }

    // ==================== 讀條 ====================

    /// <summary>
    /// 開始一段讀條（期間不可移動，可按 Esc 取消）。done 只在完成時呼叫；ended 無論完成或中斷都會呼叫一次。
    /// </summary>
    public void StartProgress(string label, string icon, float seconds, bool isBreakDoor, int doorKey, Action done, Action ended = null)
    {
        CancelActiveProgressBar();
        PlayerController me = GetLocalPlayerController();
        if (me == null || !me.IsAlive)
        {
            if (ended != null) ended();
            return;
        }
        _progressEnded = ended;
        me.AddMovementLock("progress");
        EscapeStack.Push(CancelActiveProgressBar);
        Hud.ShowProgress(label, icon);
        _activeProgressRoutine = StartCoroutine(ProgressRoutine(seconds, isBreakDoor, doorKey, done));
    }

    public void CancelActiveProgressBar()
    {
        if (_activeProgressRoutine == null) return;
        StopCoroutine(_activeProgressRoutine);
        EndProgress(false);
    }

    private void EndProgress(bool completed)
    {
        _activeProgressRoutine = null;
        EscapeStack.Remove(CancelActiveProgressBar);
        Hud.HideProgress(completed);
        PlayerController me = GetLocalPlayerController();
        if (me != null) me.RemoveMovementLock("progress");
        Action ended = _progressEnded;
        _progressEnded = null;
        if (ended != null) ended();
    }

    private IEnumerator ProgressRoutine(float seconds, bool isBreakDoor, int doorKey, Action done)
    {
        DoorBehaviors door = isBreakDoor ? GetDoorByKey(doorKey) : null;
        float nextHit = 0.25f;
        yield return null;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (!isPlayerAlive || GetLocalPlayerController() == null)
            {
                EndProgress(false);
                yield break;
            }
            if (isBreakDoor)
            {
                if (CurrentPhase != GamePhase.night || door == null || door.whetherOpen || WolfTeamUsedBreakTonight)
                {
                    if (door != null) door.successBreakDoor = false;
                    EndProgress(false);
                    yield break;
                }
                if (t >= nextHit)
                {
                    nextHit += 0.85f;
                    door.ShowBreakHit();
                    if (CameraFollow2D.Instance != null) CameraFollow2D.Instance.Shake(2f, 0.15f);
                }
            }
            Hud.SetProgress(t / seconds);
            yield return null;
        }
        EndProgress(true);
        if (done != null) done();
    }
}
