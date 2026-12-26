using System.Collections.Generic;
using UnityEngine;

/// <summary>電腦終端機的一行訊息。</summary>
public struct TerminalLine
{
    public enum Kind { System, Peer, Mine }
    public Kind Type;
    public string Sender;
    public string Text;

    public TerminalLine(Kind type, string sender, string text)
    {
        Type = type;
        Sender = sender;
        Text = text;
    }
}

/// <summary>
/// 客房電腦：
/// - 9 間客房各自保存當晚對話；任何存活玩家皆可使用被工程師連線的電腦（不限房間主人），無字數限制。
/// - 螢幕狀態（關機／開機／有新訊息）會改變畫面與房內光線，但只有看得到該房間的人才看得到變化。
/// - 白天重置所有連線。
/// </summary>
public class ComputerBehavior : MonoBehaviour
{
    public int computerKey;       // 0..8 對應 Room 1..9
    public int mode;              // 0=未連線, 1=當晚已連線
    public int skinMode = 1;      // 1=關機, 2=開啟/已讀, 3=有新訊息提示
    public int connectedKey = -1; // 連線對象的 computerKey (0..8)
    public bool belongsToEngineer;

    public readonly List<TerminalLine> History = new List<TerminalLine>();
    public bool HasNewMessage { get { return skinMode == 3; } }
    public bool IsPanelOpen { get { return _panelOpen; } }
    /// <summary>使用者應站立的位置（桌子前方）。</summary>
    public Vector2 UsePoint { get; private set; }

    private const float FrameSeconds = 0.26f;

    private GameManager _gm;
    private SpriteRenderer _sr;
    private SpriteRenderer _mark;
    private LodgeLight _glow;
    private AudioSource _hum;
    private bool _revealed = true;
    private bool _panelOpen;

    public static ComputerBehavior Create(Transform parent, Vector3 position, int roomIndex, LodgeLighting lighting, GameManager gm)
    {
        GameObject go = new GameObject("Computer" + (roomIndex + 1));
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        ComputerBehavior pc = go.AddComponent<ComputerBehavior>();
        pc._gm = gm;
        pc.computerKey = roomIndex;
        pc.UsePoint = (Vector2)position + new Vector2(0f, -8f / WhArt.Ppu);

        pc._sr = go.AddComponent<SpriteRenderer>();
        pc._sr.sortingLayerName = "Object";
        pc._sr.sortingOrder = CharacterView.SortOrder(position.y);
        pc._sr.sprite = WhArt.Frames("props", "pc_0")[0];

        BoxCollider2D box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(44f, 14f) / WhArt.Ppu;
        box.offset = new Vector2(0f, 7f) / WhArt.Ppu;

        GameObject mark = new GameObject("NewMessage");
        mark.transform.SetParent(go.transform, false);
        mark.transform.localPosition = new Vector3(0f, 50f / WhArt.Ppu, 0f);
        pc._mark = mark.AddComponent<SpriteRenderer>();
        pc._mark.sprite = WhArt.Fx("emote_alert");
        pc._mark.sortingLayerName = "Object";
        pc._mark.sortingOrder = pc._sr.sortingOrder + 60;
        pc._mark.enabled = false;

        pc._hum = go.AddComponent<AudioSource>();
        Sfx.ConfigurePositional(pc._hum, 5f);
        if (lighting != null)
        {
            pc._glow = lighting.AddLight(position + new Vector3(0f, 22f / WhArt.Ppu, 0f), 58f, new Color(0.42f, 0.86f, 0.78f), 0.75f, 3, (byte)(roomIndex + 1), false);
            pc._glow.Fade = 0f;
        }
        return pc;
    }

    /// <summary>由 NightMask 控制：看不到這間房時，螢幕一律呈現關機，狀態變化不外洩。</summary>
    public void SetRevealed(bool revealed)
    {
        _revealed = revealed;
    }

    private void Update()
    {
        int skin = _revealed ? skinMode : 1;
        Sprite[] frames = WhArt.Frames("props", skin == 1 ? "pc_0" : skin == 2 ? "pc_1" : "pc_2");
        _sr.sprite = frames[Mathf.FloorToInt(Time.time / FrameSeconds) % frames.Length];
        _mark.enabled = skin == 3;
        if (_mark.enabled)
        {
            float bob = Mathf.Floor(Mathf.PingPong(Time.time * 3.2f, 2.99f));
            _mark.transform.localPosition = new Vector3(0f, (48f + bob) / WhArt.Ppu, 0f);
        }
        if (_glow != null) _glow.Fade = Mathf.MoveTowards(_glow.Fade, skin == 1 ? 0f : skin == 2 ? 0.7f : 1f, Time.deltaTime / 0.2f);
    }

    // ---------- 狀態 ----------

    public void ResetDailyConnection()
    {
        mode = 0;
        connectedKey = -1;
        skinMode = 1;
        History.Clear();
        if (_panelOpen) TerminalPanel.Refresh(this);
    }

    public void SetConnected(int peerComputerKey)
    {
        mode = 1;
        connectedKey = peerComputerKey;
        skinMode = _panelOpen ? 2 : 3;
        History.Clear();
        History.Add(new TerminalLine(TerminalLine.Kind.System, "系統", "已建立加密連線，可開始文字交談。"));
        if (_revealed) Sfx.PlayOn(_hum, "pc_connect");
        if (_panelOpen) TerminalPanel.Refresh(this);
    }

    public void ReceiveMessage(string msg, int senderComputerKey)
    {
        if (!_panelOpen) skinMode = 3;
        string sender = belongsToEngineer ? (senderComputerKey + 1) + " 號房電腦" : "工程師（駭客）";
        History.Add(new TerminalLine(TerminalLine.Kind.Peer, sender, msg));
        if (_revealed) Sfx.PlayOn(_hum, "pc_beep");
        if (_panelOpen) TerminalPanel.Refresh(this);
    }

    public void AppendOwnSentMessage(string msg)
    {
        History.Add(new TerminalLine(TerminalLine.Kind.Mine, "我", msg));
        if (_panelOpen) TerminalPanel.Refresh(this);
    }

    public string StatusLabel
    {
        get
        {
            if (mode == 1) return HasNewMessage ? "有新訊息" : "連線中";
            return "離線";
        }
    }

    // ---------- 互動 ----------

    public void CollectOptions(List<InteractionOption> list)
    {
        list.Add(new InteractionOption(KeyCode.C, HasNewMessage ? "讀取訊息" : "使用電腦", "computer", ShowContent));
    }

    public void ShowContent()
    {
        if (_panelOpen)
        {
            CloseComputerPanel();
            return;
        }
        PlayerController body = _gm != null ? _gm.GetLocalPlayerController() : null;
        if (body == null || !body.IsAlive) return;
        _panelOpen = true;
        body.AddMovementLock("computer");
        body.HoldPose(CharacterPose.Interact, transform.position + new Vector3(0f, 0.8f, 0f));
        _gm.CallRpcPcSwitchStatus(computerKey, 2);
        TerminalPanel.Open(this);
    }

    public void CloseComputerPanel()
    {
        if (!_panelOpen) return;
        _panelOpen = false;
        TerminalPanel.Close(this);
        if (_gm == null) return;
        if (skinMode != 3) _gm.CallRpcPcSwitchStatus(computerKey, mode == 1 ? 2 : 1);
        PlayerController body = _gm.GetLocalPlayerController();
        if (body == null) return;
        body.RemoveMovementLock("computer");
        body.HoldPose(CharacterPose.Idle);
    }

    public void OnFocusLost()
    {
        CloseComputerPanel();
    }

    /// <summary>送出一則終端機訊息。</summary>
    public void SendMessageToPeer(string msg)
    {
        if (_gm == null || mode != 1 || connectedKey < 0) return;
        if (_gm.CurrentPhase != GamePhase.night) return;
        msg = msg == null ? string.Empty : msg.Trim();
        if (msg.Length > 0) _gm.CallRpcSendMsg(msg, connectedKey, computerKey);
    }
}
