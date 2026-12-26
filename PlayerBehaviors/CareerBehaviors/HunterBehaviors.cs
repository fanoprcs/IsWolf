using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 獵人：
/// - 一把僅有 1 發銀彈的獵槍，僅夜晚可射殺射程半徑內、同一空間的存活玩家，開槍瞬間顯露獵人身分。
/// - 先舉槍選定目標再扣扳機，避免誤擊；選擇面板只列出「此刻在射程內且看得見」的人，不透露其他玩家的生死。
/// </summary>
public class HunterBehaviors : CareerSkill
{
    public bool alreadyUsed;

    private readonly List<PlayerController> _inRange = new List<PlayerController>();
    private SelectionPanel _panel;

    public override void OnDayStart() { ClosePanelIfOpen(); }

    public override void ClosePanelIfOpen()
    {
        if (_panel != null) _panel.Close();
    }

    protected override void Scan()
    {
        _inRange.Clear();
        if (!GameRules.CanHunterShoot(Data, Gm.CurrentPhase, alreadyUsed))
        {
            ClosePanelIfOpen();
            return;
        }
        float best = float.MaxValue;
        foreach (PlayerController other in Gm.GetAllPlayerBodies())
        {
            if (other == null || other.IsLocal || !other.IsAlive || !SameSpace(Me, other)) continue;
            float d = Vector2.Distance(Me.transform.position, other.transform.position);
            if (d > GameConfig.HunterShootRadius) continue;
            _inRange.Add(other);
            if (d >= best) continue;
            best = d;
            SkillTarget = other;
        }
    }

    public override SkillState GetSkill()
    {
        bool night = Gm != null && Gm.CurrentPhase == GamePhase.night;
        return new SkillState
        {
            Label = "舉槍",
            Icon = "crosshair",
            Ready = night && !alreadyUsed && _inRange.Count > 0,
            Hint = alreadyUsed ? "銀彈已用盡" : !night ? "僅夜晚可用" : _inRange.Count > 0 ? "射程內 " + _inRange.Count + " 人" : "射程內沒有目標",
            Charges = alreadyUsed ? "0" : "1"
        };
    }

    public override void UseSkill()
    {
        if (Gm == null || Me == null || (_panel != null && _panel.IsOpen)) return;
        if (!GameRules.CanHunterShoot(Data, Gm.CurrentPhase, alreadyUsed))
        {
            GameEventBus.RaiseToast(alreadyUsed ? "銀彈已經用盡！" : "獵槍僅能於夜晚階段開槍！", UiTheme.Amber);
            return;
        }
        if (_inRange.Count == 0)
        {
            GameEventBus.RaiseToast("射程半徑內沒有可射擊的目標！", UiTheme.Amber);
            return;
        }

        List<SelectionPanel.Entry> entries = new List<SelectionPanel.Entry>();
        foreach (PlayerController p in _inRange)
        {
            entries.Add(new SelectionPanel.Entry
            {
                Id = p.SlotIndex,
                Portrait = WhArt.Bust(p.skinId),
                Title = p.DisplayName,
                Subtitle = Mathf.CeilToInt(Vector2.Distance(p.transform.position, Me.transform.position)) + " 步外",
                Enabled = true
            });
        }
        Me.AddMovementLock("hunter_panel");
        Sfx.Play("gun_cock");
        _panel = SelectionPanel.Open("獵槍瞄準", "只有 1 發銀彈，開槍瞬間會暴露你的獵人身分。", entries, "扣下扳機", true, Shoot, () =>
        {
            PlayerController body = Gm != null ? Gm.GetLocalPlayerController() : null;
            if (body != null) body.RemoveMovementLock("hunter_panel");
            _panel = null;
        });
    }

    private void Shoot(int slot)
    {
        if (Gm == null || alreadyUsed || !GameRules.CanHunterShoot(Gm.GetLocalPlayerData(), Gm.CurrentPhase, alreadyUsed)) return;
        PlayerSlotData target = Gm.GetPlayerDataBySlot(slot);
        PlayerController body = target != null ? Gm.GetPlayerBodyByActor(target.ActorNumber) : null;
        PlayerController me = Gm.GetLocalPlayerController();
        if (me == null || body == null || !target.IsAlive || !SameSpace(me, body) ||
            Vector2.Distance(me.transform.position, body.transform.position) > GameConfig.HunterShootRadius + 0.5f)
        {
            GameEventBus.RaiseToast("目標已逃離射程！", UiTheme.Amber);
            return;
        }
        alreadyUsed = true;
        Gm.CallRpcKillPlayer(Gm.LocalActorNumber, target.ActorNumber, (int)DeathCause.HunterShot);
        Gm.AppendSystemNotebookLog("【獵人開槍】你對 " + target.NickName + " 擊發了唯一的銀彈！");
    }
}
