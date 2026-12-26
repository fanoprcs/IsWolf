using UnityEngine;

/// <summary>
/// 屍體搬運：白天與夜晚階段，任何存活玩家靠近屍體皆可按 F 拖曳或放下。
/// 拖曳時移動速度大幅降低；放下時由搬運者送出最終位置，所有客戶端看到同一個地點。
/// </summary>
public class CorpseDragController : MonoBehaviour
{
    public PlayerController NearestCorpse { get; private set; }
    public bool IsLocalDragging { get; private set; }

    private GameManager _gm;

    private void Update()
    {
        if (_gm == null) _gm = GameManager.Instance;
        if (_gm == null || !_gm.gameStart) return;

        PlayerController me = _gm.GetLocalPlayerController();
        if (me == null || !GameRules.CanDragCorpse(_gm.GetLocalPlayerData(), _gm.CurrentPhase))
        {
            NearestCorpse = null;
            if (IsLocalDragging) DropCorpse();
            return;
        }
        IsLocalDragging = me.IsDraggingCorpse;
        NearestCorpse = IsLocalDragging
            ? _gm.GetPlayerBodyByActor(me.DraggingCorpseActorNumber)
            : _gm.FindNearestCorpse(me, true);
    }

    public void ToggleDrag()
    {
        if (_gm == null || !_gm.gameStart) return;
        PlayerController me = _gm.GetLocalPlayerController();
        if (me == null || !GameRules.CanDragCorpse(_gm.GetLocalPlayerData(), _gm.CurrentPhase)) return;

        if (me.IsDraggingCorpse)
        {
            DropCorpse();
        }
        else if (NearestCorpse != null && !NearestCorpse.IsAlive && !NearestCorpse.IsBeingDragged)
        {
            me.PlayInteract(NearestCorpse.transform.position);
            _gm.CallRpcSetCorpseDrag(NearestCorpse.ActorNumber, me.ActorNumber, NearestCorpse.transform.position);
        }
    }

    public void DropCorpse()
    {
        IsLocalDragging = false;
        if (_gm == null) return;
        PlayerController me = _gm.GetLocalPlayerController();
        if (me == null || !me.IsDraggingCorpse) return;
        PlayerController corpse = _gm.GetPlayerBodyByActor(me.DraggingCorpseActorNumber);
        Vector3 at = corpse != null ? corpse.transform.position : me.transform.position;
        _gm.CallRpcSetCorpseDrag(me.DraggingCorpseActorNumber, -1, at);
    }
}
