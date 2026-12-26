/// <summary>普通旅人：沒有主動能力，靠觀察、上鎖與討論找出狼人。</summary>
public class HumanBehaviors : CareerSkill
{
    public override SkillState GetSkill()
    {
        return new SkillState { Label = string.Empty, Icon = string.Empty, Hint = string.Empty, Ready = false };
    }

    public override void UseSkill() { }
    protected override void Scan() { }
}
