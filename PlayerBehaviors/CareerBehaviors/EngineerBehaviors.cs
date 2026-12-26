using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 工程師（駭客）：
/// - 每晚可在自己房間的電腦前選擇 1 間「非自己」客房的電腦建立連線，雙方無字數限制文字交談。
/// - 任何玩家皆可使用被連線房間的電腦（不限房主是否存活）。
/// </summary>
public class EngineerBehaviors : CareerSkill
{
    public bool alreadyUsed;

    private SelectionPanel _panel;

    public override void OnNightStart() { alreadyUsed = false; }

    public override void OnDayStart()
    {
        alreadyUsed = true;
        ClosePanelIfOpen();
    }

    public override void ClosePanelIfOpen()
    {
        if (_panel != null) _panel.Close();
    }

    protected override void Scan() { }

    private bool AtOwnComputer
    {
        get
        {
            ComputerBehavior pc = Gm != null ? Gm.Interaction.ActiveComputer : null;
            return pc != null && pc.computerKey == Gm.LocalRoomIndex;
        }
    }

    public bool CanConnectNow
    {
        get { return Gm != null && Gm.CurrentPhase == GamePhase.night && Gm.isPlayerAlive && !alreadyUsed && AtOwnComputer; }
    }

    public override SkillState GetSkill()
    {
        bool night = Gm != null && Gm.CurrentPhase == GamePhase.night;
        return new SkillState
        {
            Label = "連線",
            Icon = "link",
            Ready = CanConnectNow,
            Hint = !night ? "僅夜晚可用" : alreadyUsed ? "今晚已連線" : AtOwnComputer ? "選擇連線房間" : "回到自己的電腦前",
            Charges = night && !alreadyUsed ? "1" : "0"
        };
    }

    public override void UseSkill()
    {
        if (Gm == null || Me == null || (_panel != null && _panel.IsOpen)) return;
        if (Gm.CurrentPhase != GamePhase.night || alreadyUsed)
        {
            GameEventBus.RaiseToast("每晚僅能使用一次電腦連線能力！", UiTheme.Amber);
            return;
        }
        if (!AtOwnComputer)
        {
            GameEventBus.RaiseToast("必須在自己房間的電腦前才能建立連線。", UiTheme.Amber);
            return;
        }
        if (Gm.Interaction.ActiveComputer.IsPanelOpen) Gm.Interaction.ActiveComputer.CloseComputerPanel();

        List<SelectionPanel.Entry> entries = new List<SelectionPanel.Entry>();
        for (int room = 0; room < GameConfig.MaxRooms; room++)
        {
            PlayerSlotData owner = Gm.GetPlayerByRoomIndex(room);
            bool own = room == Gm.LocalRoomIndex;
            entries.Add(new SelectionPanel.Entry
            {
                Id = room,
                Portrait = owner != null ? WhArt.Bust(owner.SkinId) : null,
                Title = (room + 1) + " 號房",
                Subtitle = own ? "自己的房間" : owner != null ? owner.NickName : "空房",
                Enabled = !own,
                Dead = owner != null && Gm.IsKnownDead(owner)
            });
        }
        Me.AddMovementLock("engineer_panel");
        _panel = SelectionPanel.Open("建立加密連線", "每晚可連線 1 間客房的電腦，誰坐在螢幕前都能回應你。", entries, "建立連線", false, Connect, () =>
        {
            PlayerController body = Gm != null ? Gm.GetLocalPlayerController() : null;
            if (body != null) body.RemoveMovementLock("engineer_panel");
            _panel = null;
        });
    }

    private void Connect(int room)
    {
        if (Gm == null || alreadyUsed || Gm.CurrentPhase != GamePhase.night) return;
        if (!GameRules.CanEngineerConnectToRoom(Gm.LocalRoomIndex, room, GameConfig.MaxRooms))
        {
            GameEventBus.RaiseToast("無法連線自己的客房電腦！", UiTheme.Danger);
            return;
        }
        alreadyUsed = true;
        Gm.CallRpcEngineerConnected(room, Gm.LocalRoomIndex);
        string info = "已連線至【" + (room + 1) + " 號客房】的電腦，使用自己的電腦即可開始交談！";
        GameEventBus.RaiseToast(info, UiTheme.Teal);
        Gm.AppendSystemNotebookLog(info);
    }
}
