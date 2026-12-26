using UnityEngine;

/// <summary>
/// 熱沃當狼人：
/// - 僅夜晚可無限次獵殺身邊的非狼人存活玩家（無數量與冷卻限制）。
/// - 狼人領袖每晚擁有全隊共享 1 次的破門能力（操作在門前提示列），領袖陣亡自動繼承。
/// </summary>
public class WolfBehaviors : CareerSkill
{
    public bool alreadyBreak;

    private float _lastKill = -10f;

    public override void OnNightStart() { alreadyBreak = false; }
    public override void OnDayStart() { alreadyBreak = true; }

    protected override void Scan()
    {
        if (Gm.CurrentPhase != GamePhase.night) return;
        alreadyBreak = Gm.WolfTeamUsedBreakTonight;
        float best = GameConfig.WolfKillRadius;
        foreach (PlayerController other in Gm.GetAllPlayerBodies())
        {
            if (other == null || other.IsLocal || !other.IsAlive || other.playerCareer == Careers.wolf) continue;
            if (!SameSpace(Me, other)) continue;
            float d = Vector2.Distance(Me.transform.position, other.transform.position);
            if (d > best) continue;
            best = d;
            SkillTarget = other;
        }
    }

    public override SkillState GetSkill()
    {
        bool night = Gm != null && Gm.CurrentPhase == GamePhase.night;
        return new SkillState
        {
            Label = "獵殺",
            Icon = "claw",
            Ready = night && SkillTarget != null,
            Hint = !night ? "僅夜晚可用" : SkillTarget != null ? SkillTarget.DisplayName : "靠近獵物",
            Charges = string.Empty
        };
    }

    public override void UseSkill()
    {
        if (Gm == null || SkillTarget == null || !SkillTarget.IsAlive) return;
        if (Gm.CurrentPhase != GamePhase.night || !Gm.isPlayerAlive) return;
        if (Time.time - _lastKill < 0.35f) return; // 避免同一次按鍵對同一目標重複送出
        _lastKill = Time.time;
        Gm.CallRpcKillPlayer(Gm.LocalActorNumber, SkillTarget.ActorNumber, (int)DeathCause.WolfKill);
        SkillTarget = null;
    }
}
