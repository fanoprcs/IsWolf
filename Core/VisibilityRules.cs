using System.Collections.Generic;

/// <summary>另一名角色在本地玩家眼中的呈現方式。</summary>
public enum EntityVisibility
{
    /// <summary>外觀與名字都清楚可見。</summary>
    Visible,
    /// <summary>只看得到黑影輪廓，無法辨識身分。</summary>
    Silhouette,
    /// <summary>完全不可見（不繪製、不發出任何可見特效）。</summary>
    Hidden
}

/// <summary>
/// 夜晚視野規則（純函式，供 NightMask 套用並由單元測試鎖定）：
/// 靜態場景可以留下極暗的輪廓，但玩家、屍體、名字與電腦狀態一律依此規則決定，永遠不會因光影效果外洩。
/// roomIndex = -1 代表不在任何客房內（走廊、公區或大門外）。
/// </summary>
public static class VisibilityRules
{
    /// <summary>只有「夜晚且本地玩家存活」時才套用視野限制；幽靈與其他階段全開。</summary>
    public static bool NightRulesApply(GamePhase phase, bool viewerAlive)
    {
        return phase == GamePhase.night && viewerAlive;
    }

    /// <summary>某間客房的內部（含燈光、電腦畫面）是否對本地玩家可見。</summary>
    public static bool IsRoomRevealed(bool nightRules, int viewerRoom, int roomIndex)
    {
        return !nightRules || viewerRoom == roomIndex;
    }

    public static EntityVisibility ForBody(bool nightRules, int viewerRoom, int targetRoom)
    {
        if (!nightRules) return EntityVisibility.Visible;
        if (targetRoom >= 0) return targetRoom == viewerRoom ? EntityVisibility.Visible : EntityVisibility.Hidden;
        if (viewerRoom < 0) return EntityVisibility.Visible;
        // 從房內看門外：不論活人或倒地的屍體都只剩黑影，認不出是誰
        return EntityVisibility.Silhouette;
    }

    /// <summary>幽靈只有亡者看得到。</summary>
    public static EntityVisibility ForGhost(bool viewerAlive, bool isOwnGhost)
    {
        return !viewerAlive || isOwnGhost ? EntityVisibility.Visible : EntityVisibility.Hidden;
    }

    /// <summary>畫面上方的存活人數：死訊要到會議才公布，在那之前照舊計入，數字才不會洩漏有人遇害。</summary>
    public static int ShownAliveCount(IList<PlayerSlotData> players)
    {
        int count = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].IsAlive || !players[i].DeathAnnounced) count++;
        }
        return count;
    }
}
