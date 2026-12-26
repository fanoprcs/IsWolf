using System;

/// <summary>
/// 單名玩家在對局中的權威資料模型，統一由 ActorNumber 與 SlotIndex (0..8) 索引。
/// 徹底取代過去以 ActorNumber-1 存取陣列與 List&lt;int&gt; 魔術數字的脆弱寫法。
/// </summary>
[Serializable]
public class PlayerSlotData
{
    public int ActorNumber;
    public int SlotIndex;       // 0..TotalPlayers-1，用於 UI 格位與投票陣列
    public int RoomIndex;       // 0..8，分配到的實體客房編號（對應 Room 1..9）
    public string NickName;
    public Careers Career;
    public int SkinId;          // 1..9
    public bool IsAlive;
    public bool IsExiled;       // 當輪被投票放逐，夜晚會被鎖在大門外
    public bool IsWolfLeader;
    public DeathCause CauseOfDeath;
    public bool DeathAnnounced; // 死訊已在會議中公布；在那之前，畫面上的存活人數照舊計入

    public bool IsWolf
    {
        get { return Career == Careers.wolf; }
    }

    public int RoomNumberDisplay
    {
        get { return RoomIndex + 1; }
    }

    public PlayerSlotData(int actorNumber, int slotIndex, int roomIndex, string nickName, Careers career, int skinId)
    {
        ActorNumber = actorNumber;
        SlotIndex = slotIndex;
        RoomIndex = roomIndex;
        NickName = nickName;
        Career = career;
        SkinId = skinId;
        IsAlive = true;
        IsExiled = false;
        IsWolfLeader = false;
        CauseOfDeath = DeathCause.None;
    }
}
