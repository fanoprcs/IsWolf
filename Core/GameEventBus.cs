using System;

/// <summary>聊天頻道：會議（含遺言）、狼人夜聊、幽靈。</summary>
public enum ChatChannel
{
    Discussion,
    Wolf,
    Ghost
}

public struct ChatLine
{
    public ChatChannel Channel;
    public int Actor;
    public string Sender;
    public string Text;
    public bool IsLocal;
}

/// <summary>
/// 輕量事件匯流排，解耦 GameManager、UI、語音、門禁、地圖與音效模組。
/// 場景銷毀時務必呼叫 ClearAll() 避免殘留事件監聽。
/// </summary>
public static class GameEventBus
{
    public static event Action<GamePhase, int, float> OnPhaseChanged;       // (phase, dayNumber, durationSeconds)
    public static event Action<PlayerSlotData, DeathCause> OnPlayerDied;    // (victim, cause)
    public static event Action<int> OnWolfLeaderChanged;                    // (newLeaderActorNumber)
    public static event Action<PlayerSlotData> OnPlayerExiled;              // (exiledPlayer)
    public static event Action<VictoryResult> OnGameOver;                   // (result)
    public static event Action<string, UnityEngine.Color> OnToastMessage;   // (message, color)
    public static event Action<string> OnLocalAreaChanged;                  // (areaDisplayName)
    public static event Action<int, bool> OnPlayerMicChanged;               // (slotIndex, isSpeaking)
    public static event Action<ChatLine> OnChatReceived;                    // 僅收到本地玩家有權閱讀的訊息

    public static void RaisePhaseChanged(GamePhase phase, int dayNumber, float durationSeconds)
    {
        if (OnPhaseChanged != null) OnPhaseChanged(phase, dayNumber, durationSeconds);
    }

    public static void RaisePlayerDied(PlayerSlotData victim, DeathCause cause)
    {
        if (OnPlayerDied != null) OnPlayerDied(victim, cause);
    }

    public static void RaiseWolfLeaderChanged(int newLeaderActorNumber)
    {
        if (OnWolfLeaderChanged != null) OnWolfLeaderChanged(newLeaderActorNumber);
    }

    public static void RaisePlayerExiled(PlayerSlotData exiledPlayer)
    {
        if (OnPlayerExiled != null) OnPlayerExiled(exiledPlayer);
    }

    public static void RaiseGameOver(VictoryResult result)
    {
        if (OnGameOver != null) OnGameOver(result);
    }

    public static void RaiseToast(string message, UnityEngine.Color color)
    {
        if (OnToastMessage != null) OnToastMessage(message, color);
    }

    public static void RaiseLocalAreaChanged(string areaDisplayName)
    {
        if (OnLocalAreaChanged != null) OnLocalAreaChanged(areaDisplayName);
    }

    public static void RaisePlayerMicChanged(int slotIndex, bool isSpeaking)
    {
        if (OnPlayerMicChanged != null) OnPlayerMicChanged(slotIndex, isSpeaking);
    }

    public static void RaiseChat(ChatLine line)
    {
        if (OnChatReceived != null) OnChatReceived(line);
    }

    /// <summary>清除對局內的監聽。提示訊息由跨場景常駐的 ToastLayer 訂閱，因此不在此清除。</summary>
    public static void ClearAll()
    {
        OnPhaseChanged = null;
        OnPlayerDied = null;
        OnWolfLeaderChanged = null;
        OnPlayerExiled = null;
        OnGameOver = null;
        OnLocalAreaChanged = null;
        OnPlayerMicChanged = null;
        OnChatReceived = null;
    }
}
