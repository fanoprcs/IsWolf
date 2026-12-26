using System;

/// <summary>
/// 職業列舉（保留既有欄位名稱與數值，確保 Unity 場景序列化相容）。
/// </summary>
public enum Careers
{
    wolf = 0,
    human = 1,
    hunter = 2,
    doctor = 3,
    engineer = 4
}

/// <summary>
/// 遊戲階段列舉（保留前三個值與既有相容，新增討論、遺言與結算階段）。
/// </summary>
public enum GamePhase
{
    day = 0,
    night = 1,
    vote = 2,
    discussion = 3,
    lastWords = 4,
    gameOver = 5
}

public enum DeathCause
{
    None = -1,
    WolfKill = 0,
    HunterShot = 1,
    ExileFreeze = 2,
    Disconnect = 3
}

public enum Faction
{
    None = 0,
    Travelers = 1,
    Werewolves = 2
}

public enum TimingPreset
{
    Standard = 0,   // 5m / 5m / 10m / 30s / 60s
    FastMatch = 1,  // 90s / 90s / 180s / 30s / 30s
    DevTest = 2     // 30s / 30s / 45s / 20s / 15s
}

public enum MapLayoutMode
{
    Random = 0,
    ClassicManor = 1,
    TwinCorridors = 2,
    GrandLoop = 3
}

[Serializable]
public struct PhaseTimingConfig
{
    public float nightSeconds;
    public float daySeconds;
    public float discussionSeconds;
    public float voteSeconds;
    public float lastWordsSeconds;

    public static PhaseTimingConfig FromPreset(TimingPreset preset)
    {
        switch (preset)
        {
            case TimingPreset.FastMatch:
                return new PhaseTimingConfig
                {
                    nightSeconds = 90f,
                    daySeconds = 90f,
                    discussionSeconds = 180f,
                    voteSeconds = 30f,
                    lastWordsSeconds = 30f
                };
            case TimingPreset.DevTest:
                return new PhaseTimingConfig
                {
                    nightSeconds = 30f,
                    daySeconds = 30f,
                    discussionSeconds = 45f,
                    voteSeconds = 20f,
                    lastWordsSeconds = 15f
                };
            case TimingPreset.Standard:
            default:
                return new PhaseTimingConfig
                {
                    nightSeconds = 300f,
                    daySeconds = 300f,
                    discussionSeconds = 600f,
                    voteSeconds = 30f,
                    lastWordsSeconds = 60f
                };
        }
    }
}

public static class RoomPropKeys
{
    public const string TimingPreset = "wh_timing";
    public const string MapLayout = "wh_map";
    public const string SoloRole = "wh_solo_role";
    public const string PlayerScene = "scene";
    /// <summary>房間流程：start = 房主已按下開始，所有人進入載入畫面。</summary>
    public const string Flow = "wh_flow";
    public const string FlowStart = "start";
    /// <summary>身分已經發出，對局進行中。</summary>
    public const string FlowDealt = "dealt";
    /// <summary>玩家是否正在等候廳開啟麥克風。</summary>
    public const string PlayerMic = "wh_mic";
}

public static class VoiceGroups
{
    /// <summary>討論、投票與遺言階段公共頻道。</summary>
    public const byte GlobalDiscussion = 0;
    /// <summary>狼人夜晚專屬私密語音頻道。</summary>
    public const byte WolfNight = 1;
    /// <summary>亡者幽靈專屬語音頻道。</summary>
    public const byte Ghost = 2;
}

public static class GameConfig
{
    public const int MaxPlayers = 9;
    public const int MaxRooms = 9;
    public const int VictoryDay = 5;

    public const float BaseMoveSpeed = 3.2f;
    public const float DragCorpseSpeedMultiplier = 0.52f;
    public const float GhostMoveSpeed = 4.2f;

    /// <summary>與門洞邊緣的距離。</summary>
    public const float DoorInteractRadius = 0.58f;
    public const float ComputerInteractRadius = 0.85f;
    public const float CorpseInteractRadius = 1.0f;
    public const float WolfKillRadius = 1.15f;
    public const float HunterShootRadius = 3.5f;

    public const float LockDoorDuration = 1.8f;
    public const float UnlockDoorDuration = 1.2f;
    public const float WolfBreakDoorDuration = 6.0f;
    public const float DoctorCheckDuration = 3.5f;

    public static string GetCareerDisplayName(Careers career)
    {
        switch (career)
        {
            case Careers.wolf: return "熱沃當狼人";
            case Careers.engineer: return "工程師（駭客）";
            case Careers.doctor: return "醫生";
            case Careers.hunter: return "獵人";
            case Careers.human:
            default: return "普通旅人";
        }
    }

    public static string GetCareerDescription(Careers career, bool isWolfLeader)
    {
        switch (career)
        {
            case Careers.wolf:
                return isWolfLeader
                    ? "【狼人領袖】夜晚可無限獵殺身邊旅人，每晚全隊共享一次破門能力（含山莊大門），並可使用狼人專屬夜聊語音與文字頻道。"
                    : "【熱沃當狼人】夜晚可無限獵殺身邊旅人，並與同伴共用夜晚語音與文字頻道。若狼人領袖陣亡，你將有機會繼承破門能力。";
            case Careers.engineer:
                return "【工程師（駭客）】每晚可使用客房電腦選擇一間（非自己）的客房電腦連線，雙方無字數限制進行秘密文字交談。";
            case Careers.doctor:
                return "【醫生】白天與夜晚皆可無限次檢驗身邊屍體，得知死者是否為狼人；被放逐者若凍死門外，可於隔日白天外出檢驗。";
            case Careers.hunter:
                return "【獵人】擁有一把只剩一發銀彈的獵槍，夜晚可射殺射程半徑內的任意存活玩家，開槍瞬間會暴露獵人身分。";
            case Careers.human:
            default:
                return "【普通旅人】沒有特殊能力，請善用房門上鎖、門鈴確認與白天觀察屍體和破壞痕跡，與夥伴找出潛伏山莊的狼人！";
        }
    }

    public static string GetPhaseDisplayName(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.night: return "晚上";
            case GamePhase.day: return "白天";
            case GamePhase.discussion: return "討論";
            case GamePhase.vote: return "投票";
            case GamePhase.lastWords: return "遺言";
            case GamePhase.gameOver: return "結算";
            default: return "";
        }
    }

    public static string GetDayLabel(int dayNumber)
    {
        string[] cn = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        if (dayNumber >= 1 && dayNumber < cn.Length)
        {
            return "第" + cn[dayNumber] + "日";
        }
        return "第" + dayNumber + "日";
    }

    public static string GetTimingPresetLabel(TimingPreset preset)
    {
        switch (preset)
        {
            case TimingPreset.FastMatch: return "快速對戰";
            case TimingPreset.DevTest: return "短局測試";
            case TimingPreset.Standard:
            default: return "標準規則";
        }
    }

    /// <summary>三個主要階段的長度，例如「夜晚 5・白天 5・討論 10 分」。</summary>
    public static string GetTimingSummary(TimingPreset preset)
    {
        PhaseTimingConfig t = PhaseTimingConfig.FromPreset(preset);
        bool minutes = t.nightSeconds % 60f == 0f && t.daySeconds % 60f == 0f && t.discussionSeconds % 60f == 0f;
        float unit = minutes ? 60f : 1f;
        return "夜晚 " + t.nightSeconds / unit + "・白天 " + t.daySeconds / unit + "・討論 " + t.discussionSeconds / unit + (minutes ? " 分" : " 秒");
    }

    public static string GetMapLayoutLabel(MapLayoutMode mode)
    {
        switch (mode)
        {
            case MapLayoutMode.ClassicManor: return "經典山莊";
            case MapLayoutMode.TwinCorridors: return "雙排長廊";
            case MapLayoutMode.GrandLoop: return "環形山莊";
            case MapLayoutMode.Random:
            default: return "隨機山莊";
        }
    }
}
