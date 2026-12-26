using System.Collections.Generic;
using Photon.Pun;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using UnityEngine;

/// <summary>
/// Photon Voice 語音頻道與麥克風控制器：依遊戲階段與玩家身分嚴格隔離語音 InterestGroup。
/// - Group 0：等候廳、討論／投票／遺言（遺言階段僅放逐者可發話，全員聆聽）與結算階段。
/// - Group 1：狼人夜晚私密語音頻道（僅存活狼人發話與收聽）。
/// - Group 2：幽靈頻道（死亡玩家專屬語音交流，絕不干擾存活玩家）。
/// - 麥克風裝置只在玩家主動開麥期間才會啟用錄音；每次切換階段一律先關閉麥克風，避免意外漏音。
/// </summary>
public class MicrophoneManager : MonoBehaviour
{
    public Recorder recorder;

    public bool isMicrophoneEnabled = false;
    public bool CanTransmitNow { get; private set; }
    public byte ActiveTransmitGroup { get; private set; }
    public string ActiveChannelLabel { get; private set; }

    private static readonly byte[] AllGroups = { VoiceGroups.GlobalDiscussion, VoiceGroups.WolfNight, VoiceGroups.Ghost };
    private static readonly byte[] Silence = new byte[0];

    private PunVoiceClient _voiceClient;
    private byte[] _desiredListenGroups = Silence;
    private bool _pendingGroupSync;

    private void Awake()
    {
        if (recorder == null) recorder = GetComponent<Recorder>();
        if (recorder != null)
        {
            // 加入房間時不自動錄音：麥克風裝置只在玩家主動開麥後才會被啟用
            recorder.RecordWhenJoined = false;
            recorder.TransmitEnabled = false;
            recorder.RecordingEnabled = false;
        }
        ActiveChannelLabel = "靜音";
    }

    private void OnDestroy()
    {
        if (recorder == null) return;
        recorder.TransmitEnabled = false;
        recorder.RecordingEnabled = false;
    }

    private void Update()
    {
        // 語音伺服器比遊戲房間晚連上；連上後自動套用先前排隊的頻道訂閱
        if (_pendingGroupSync && TryApplyVoiceInterestGroups()) _pendingGroupSync = false;
        if (GameInput.KeyDown(KeyCode.V)) ToggleCurrentChannelMicrophone();
    }

    /// <summary>等候廳：所有人共用公開頻道，麥克風預設關閉。</summary>
    public void EnterWaitingRoom()
    {
        SetVoicePolicy(true, VoiceGroups.GlobalDiscussion, new[] { VoiceGroups.GlobalDiscussion }, "等候廳語音");
    }

    /// <summary>依據目前遊戲階段、本地玩家生死／職業與放逐者，切換語音頻道與收聽群組。</summary>
    public void ApplyPhaseVoiceRules(GamePhase phase, PlayerSlotData localData, int exiledActorNumber)
    {
        if (localData == null)
        {
            SetVoicePolicy(false, VoiceGroups.GlobalDiscussion, Silence, "靜音");
            return;
        }
        if (phase == GamePhase.gameOver)
        {
            SetVoicePolicy(true, VoiceGroups.GlobalDiscussion, new[] { VoiceGroups.GlobalDiscussion }, "賽後自由語音");
            return;
        }
        if (!localData.IsAlive)
        {
            // 死亡幽靈：可於幽靈頻道發話與互聽；討論／投票／遺言可旁聽公共頻道
            bool listenPublic = phase == GamePhase.discussion || phase == GamePhase.vote || phase == GamePhase.lastWords;
            SetVoicePolicy(true, VoiceGroups.Ghost,
                listenPublic ? new[] { VoiceGroups.GlobalDiscussion, VoiceGroups.Ghost } : new[] { VoiceGroups.Ghost }, "幽靈語音頻道");
            return;
        }

        switch (phase)
        {
            case GamePhase.night:
                if (localData.IsWolf) SetVoicePolicy(true, VoiceGroups.WolfNight, new[] { VoiceGroups.WolfNight }, "狼人夜晚私密頻道");
                else SetVoicePolicy(false, VoiceGroups.GlobalDiscussion, Silence, "夜晚靜音");
                break;
            case GamePhase.day:
                // 白天階段：存活者保持靜音（避免場外報點），等待討論階段統一開麥
                SetVoicePolicy(false, VoiceGroups.GlobalDiscussion, Silence, "白天探索（靜音）");
                break;
            case GamePhase.discussion:
            case GamePhase.vote:
                SetVoicePolicy(true, VoiceGroups.GlobalDiscussion, new[] { VoiceGroups.GlobalDiscussion }, "大廳討論語音");
                break;
            case GamePhase.lastWords:
                bool isExiled = localData.ActorNumber == exiledActorNumber;
                SetVoicePolicy(isExiled, VoiceGroups.GlobalDiscussion, new[] { VoiceGroups.GlobalDiscussion }, isExiled ? "遺言發言頻道" : "聆聽遺言中");
                break;
        }
    }

    private void SetVoicePolicy(bool canTransmit, byte transmitGroup, byte[] listenGroups, string channelLabel)
    {
        CanTransmitNow = canTransmit;
        ActiveTransmitGroup = transmitGroup;
        ActiveChannelLabel = channelLabel;
        _desiredListenGroups = listenGroups;
        if (recorder != null) recorder.InterestGroup = transmitGroup;

        SetTransmitState(false);
        _pendingGroupSync = !TryApplyVoiceInterestGroups();
    }

    private bool TryApplyVoiceInterestGroups()
    {
        if (_voiceClient == null) _voiceClient = GetComponent<PunVoiceClient>();
        if (_voiceClient == null || _voiceClient.Client == null || !_voiceClient.Client.InRoom) return false;

        List<byte> leave = new List<byte>();
        foreach (byte g in AllGroups)
        {
            if (System.Array.IndexOf(_desiredListenGroups, g) < 0) leave.Add(g);
        }
        _voiceClient.Client.OpChangeGroups(leave.Count > 0 ? leave.ToArray() : null, _desiredListenGroups.Length > 0 ? _desiredListenGroups : null);
        return true;
    }

    /// <summary>切換目前頻道的麥克風；此階段不可發言時給予說明。</summary>
    public void ToggleCurrentChannelMicrophone()
    {
        if (!CanTransmitNow)
        {
            GameEventBus.RaiseToast("目前階段不可開啟麥克風（" + ActiveChannelLabel + "）。", UiTheme.Amber);
            return;
        }
        SetTransmitState(!isMicrophoneEnabled);
        Sfx.Play(isMicrophoneEnabled ? "ui_confirm" : "ui_toggle", 0.6f);
        GameEventBus.RaiseToast(isMicrophoneEnabled ? "麥克風已開啟（" + ActiveChannelLabel + "）" : "麥克風已關閉", isMicrophoneEnabled ? UiTheme.Good : UiTheme.PaperDim);
    }

    public void SetTransmitState(bool enabled)
    {
        bool before = isMicrophoneEnabled;
        isMicrophoneEnabled = enabled && CanTransmitNow;
        if (recorder != null)
        {
            recorder.InterestGroup = ActiveTransmitGroup;
            recorder.RecordingEnabled = isMicrophoneEnabled;
            recorder.TransmitEnabled = isMicrophoneEnabled;
        }
        if (before != isMicrophoneEnabled) ShareState();
    }

    /// <summary>讓其他人看得到誰開著麥克風：對局中經由 GameManager（依身分過濾），等候廳則用玩家屬性。</summary>
    private void ShareState()
    {
        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            if (gm.gameStart) gm.BroadcastLocalMicState(isMicrophoneEnabled);
            return;
        }
        if (!PhotonNetwork.InRoom) return;
        PhotonNetwork.LocalPlayer.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomPropKeys.PlayerMic, isMicrophoneEnabled } });
    }
}
