using UnityEngine;

/// <summary>醫生：白天與夜晚皆可無限次讀條檢驗身邊屍體的陣營（狼人／旅人）。</summary>
public class DoctorBehaviors : CareerSkill
{
    public override string MarkerSprite { get { return "ring_use"; } }

    protected override void Scan()
    {
        if (GameRules.CanDoctorInspect(Data, Gm.CurrentPhase)) SkillTarget = Gm.FindNearestCorpse(Me, false);
    }

    public override SkillState GetSkill()
    {
        bool phaseOk = Gm != null && GameRules.CanDoctorInspect(Data, Gm.CurrentPhase);
        return new SkillState
        {
            Label = "驗屍",
            Icon = "magnifier",
            Ready = phaseOk && SkillTarget != null,
            Hint = !phaseOk ? "此階段無法驗屍" : SkillTarget != null ? SkillTarget.DisplayName : "靠近屍體",
            Charges = string.Empty
        };
    }

    public override void UseSkill()
    {
        if (Gm == null || SkillTarget == null || Me == null || !GameRules.CanDoctorInspect(Data, Gm.CurrentPhase)) return;
        PlayerSlotData target = Gm.GetPlayerDataByActor(SkillTarget.ActorNumber);
        if (target == null) return;

        PlayerController me = Me;
        me.HoldPose(CharacterPose.Inspect, SkillTarget.transform.position);
        Sfx.Play("exam", 0.8f);
        Gm.StartProgress("檢驗 " + target.NickName, "magnifier", GameConfig.DoctorCheckDuration, false, -1, () => ReportResult(target),
            () => me.HoldPose(CharacterPose.Idle));
    }

    private void ReportResult(PlayerSlotData target)
    {
        string msg = target.IsWolf
            ? "【驗屍結果】" + target.NickName + " 是【熱沃當狼人】！"
            : "【驗屍結果】" + target.NickName + " 是【旅人陣營（人類）】。";
        Color c = target.IsWolf ? UiTheme.Danger : UiTheme.Ice;
        GameEventBus.RaiseToast(msg, c);
        Sfx.Play(target.IsWolf ? "reveal_wolf" : "reveal_human", 0.7f);
        Gm.AppendSystemNotebookLog("<color=#" + ColorUtility.ToHtmlStringRGB(target.IsWolf ? UiTheme.InkDanger : UiTheme.InkGood) + ">" + msg + "</color>");
    }
}
