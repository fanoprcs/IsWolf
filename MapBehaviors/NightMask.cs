using UnityEngine;

/// <summary>
/// 夜晚視野總管（僅本地端視覺）：每幀依玩家實際位置計算所在空間，並把 VisibilityRules 的結果套用到
/// - 靜態場景：交給 LodgeLighting 以漸變的方式壓暗／亮起客房與走廊。
/// - 動態資訊：玩家、屍體、名字、電腦畫面在規則改變的同一幀立即顯示或停止繪製。
/// 場景明暗再怎麼調整都不影響資訊可見性，兩者完全分離。
/// </summary>
[DefaultExecutionOrder(150)]
public class NightMask : MonoBehaviour
{
    private GameManager _gm;
    private bool _instant = true;
    private int _viewerRoom = -2;
    private bool _rules;

    /// <summary>目前是否套用夜晚視野限制。</summary>
    public bool RulesActive { get { return _rules; } }
    public int ViewerRoom { get { return _viewerRoom; } }

    private void Start()
    {
        _gm = GameManager.Instance;
    }

    /// <summary>階段切換或傳送後呼叫：下一次套用時場景明暗直接到位，不做漸變。</summary>
    public void RefreshNightVisibility(bool instant = false)
    {
        if (instant) _instant = true;
        Apply();
    }

    private void LateUpdate()
    {
        Apply();
    }

    private void Apply()
    {
        if (_gm == null) _gm = GameManager.Instance;
        if (_gm == null || _gm.MapBuilder == null || !_gm.MapBuilder.IsBuilt) return;

        LodgePlan plan = _gm.MapBuilder.Plan;
        PlayerController me = _gm.GetLocalPlayerController();
        _rules = VisibilityRules.NightRulesApply(_gm.CurrentPhase, _gm.isPlayerAlive);
        foreach (PlayerController body in _gm.GetAllPlayerBodies())
        {
            if (body != null) body.UpdateOccupancy(plan);
        }
        _viewerRoom = me != null && me.IsInsideRoom ? me.CurrentRoomIndex : -1;

        LodgeLighting lighting = LodgeLighting.Instance;
        if (lighting != null)
        {
            for (int r = 0; r < GameConfig.MaxRooms; r++)
            {
                lighting.SetRoomVisible(r, VisibilityRules.IsRoomRevealed(_rules, _viewerRoom, r), _instant);
            }
            lighting.SetOutsideDim(_rules && _viewerRoom >= 0, _instant);
        }
        _instant = false;

        foreach (PlayerController body in _gm.GetAllPlayerBodies())
        {
            if (body == null) continue;
            body.ApplyVisibility(body.IsLocal
                ? EntityVisibility.Visible
                : VisibilityRules.ForBody(_rules, _viewerRoom, body.IsInsideRoom ? body.CurrentRoomIndex : -1));
        }

        ComputerBehavior[] pcs = _gm.GetAllComputers();
        if (pcs == null) return;
        for (int i = 0; i < pcs.Length; i++)
        {
            if (pcs[i] != null) pcs[i].SetRevealed(VisibilityRules.IsRoomRevealed(_rules, _viewerRoom, i));
        }
    }
}
