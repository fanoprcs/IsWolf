using UnityEngine;

/// <summary>職業能力在 HUD 上的即時狀態。</summary>
public struct SkillState
{
    public string Label;
    public string Icon;
    /// <summary>目前無法使用的原因或使用提示。</summary>
    public string Hint;
    public bool Ready;
    /// <summary>剩餘次數標示（空字串 = 無限次）。</summary>
    public string Charges;
}

/// <summary>職業能力共同介面：HUD 只認得這個介面，新增職業不需要改動 HUD。</summary>
public interface ICareerSkill
{
    SkillState GetSkill();
    void UseSkill();
    /// <summary>目前鎖定的對象（腳下會顯示標記）；沒有則為 null。</summary>
    PlayerController SkillTarget { get; }
    /// <summary>標記樣式：ring_target 具威脅、ring_use 可互動。</summary>
    string MarkerSprite { get; }
}

/// <summary>職業控制器共用基底：取得本地角色並處理「空白鍵使用能力」。</summary>
public abstract class CareerSkill : MonoBehaviour, ICareerSkill
{
    protected GameManager Gm { get; private set; }
    protected PlayerController Me { get; private set; }
    protected PlayerSlotData Data { get; private set; }

    public PlayerController SkillTarget { get; protected set; }
    public virtual string MarkerSprite { get { return "ring_target"; } }

    public abstract SkillState GetSkill();
    public abstract void UseSkill();
    protected abstract void Scan();

    public virtual void OnNightStart() { }
    public virtual void OnDayStart() { }
    public virtual void ClosePanelIfOpen() { }

    protected virtual void Update()
    {
        Gm = GameManager.Instance;
        if (Gm == null || !Gm.gameStart) return;
        Me = Gm.GetLocalPlayerController();
        Data = Gm.GetLocalPlayerData();
        SkillTarget = null;
        if (Me == null || Data == null || !Data.IsAlive) return;
        Scan();
        if (Me.CanMoveNow && GameInput.KeyDown(KeyCode.Space)) UseSkill();
    }

    /// <summary>不隔牆：雙方必須在同一間客房內，或都在客房之外。</summary>
    protected static bool SameSpace(PlayerController a, PlayerController b)
    {
        return a.CurrentRoomIndex == b.CurrentRoomIndex;
    }
}
