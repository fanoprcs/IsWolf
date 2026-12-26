using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 設定選單（任何畫面按 Esc 或點齒輪開啟）：聲音、畫面、按鍵三個分頁，
/// 並提供遊戲說明、離開房間與離開遊戲。所有設定即時生效並保存。
/// </summary>
public class Settings : MonoBehaviour
{
    private const string PrefShake = "wh_shake";
    private const string PrefFlash = "wh_flash";

    /// <summary>是否允許鏡頭震動。</summary>
    public static bool ShakeEnabled { get { return PlayerPrefs.GetInt(PrefShake, 1) == 1; } }
    /// <summary>是否允許全螢幕閃光（對閃光敏感的玩家可關閉）。</summary>
    public static bool FlashEnabled { get { return PlayerPrefs.GetInt(PrefFlash, 1) == 1; } }

    private static readonly Vector2Int[] Sizes =
    {
        new Vector2Int(1024, 768), new Vector2Int(1280, 720), new Vector2Int(1600, 900),
        new Vector2Int(1920, 1080), new Vector2Int(2560, 1440)
    };

    private static readonly string[] TabNames = { "聲音", "畫面", "按鍵" };
    private static readonly string[] TabIcons = { "speaker", "screen", "edit" };

    private static Settings _i;

    private RectTransform _host;
    private RectTransform _window;
    private RectTransform _page;
    private readonly PixelButton[] _tabs = new PixelButton[3];

    public static bool IsOpen { get { return _i != null && _i._window != null; } }

    private void Awake()
    {
        _i = this;
    }

    public static void Open()
    {
        if (_i._window != null) return;
        _i.Build();
    }

    private void Close()
    {
        EscapeStack.Remove(Close);
        if (_window == null) return;
        Sfx.Play("ui_close", 0.7f);
        RectTransform host = _host;
        _window = null;
        _host = null;
        LockMovement(false);
        CanvasGroup g = UiKit.Group(host);
        g.blocksRaycasts = false;
        PanelMotion.Close((RectTransform)host.GetChild(1), false, 0f, -8f, 0.12f, () => Destroy(host.gameObject));
    }

    /// <summary>換場時直接收掉，不播動畫與音效。</summary>
    public static void Dismiss()
    {
        if (!IsOpen) return;
        EscapeStack.Remove(_i.Close);
        Destroy(_i._host.gameObject);
        _i._window = null;
        _i._host = null;
        LockMovement(false);
    }

    private static void LockMovement(bool on)
    {
        PlayerController body = GameManager.Instance != null ? GameManager.Instance.GetLocalPlayerController() : null;
        if (body == null) return;
        if (on) body.AddMovementLock("settings");
        else body.RemoveMovementLock("settings");
    }

    private void Build()
    {
        bool inRoom = PhotonNetwork.InRoom;
        bool inMatch = SceneFlow.Active == SceneFlow.Match;
        _host = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Modal), "Settings"));
        UiKit.Fill(UiKit.Solid(_host, UiTheme.WithAlpha(UiTheme.Ink, inMatch ? 0.45f : 0.6f), "Dim", true));
        RectTransform body = UiKit.Window(_host, "設定", "gear", 420, 274, Close, out _window);

        for (int i = 0; i < 3; i++)
        {
            int index = i;
            PixelButton tab = UiKit.Tile(body, "tab_", () => ShowPage(index), "Tab_" + TabNames[i]);
            UiKit.At(tab, Anchor.TopLeft, 6f + i * 88f, -10f, 84f, 24f);
            Text label = UiKit.Label(tab.Content, TabNames[i], UiTheme.Paper, TextAnchor.MiddleCenter);
            UiKit.Fill(label, 16f, 2f, 0f, 2f);
            UiKit.At(UiKit.Icon(tab.Content, TabIcons[i]), Anchor.Left, 14f, 0f, 16f, 16f);
            _tabs[i] = tab;
        }
        Image inset = UiKit.Panel(body, "panel_inset", "Page", false);
        _page = UiKit.Fill((RectTransform)inset.transform, 0f, 33f, 0f, 36f);

        PixelButton guide = UiKit.Button(body, ButtonStyle.Secondary, "遊戲說明", "help", GuidePanel.Open, "Btn_Guide");
        UiKit.At(guide, Anchor.BottomLeft, 0f, 0f, 104f, 26f);
        if (inRoom)
        {
            PixelButton leave = UiKit.Button(body, ButtonStyle.Danger, inMatch ? "離開對局" : "離開房間", "exit", () => AskLeave(inMatch), "Btn_LeaveRoom");
            UiKit.At(leave, Anchor.Bottom, 2f, 0f, 110f, 26f);
        }
        PixelButton quit = UiKit.Button(body, ButtonStyle.Danger, "離開遊戲", "cross", AskQuit, "Btn_QuitGame");
        UiKit.At(quit, Anchor.BottomRight, 0f, 0f, 104f, 26f);

        ShowPage(0);
        EscapeStack.Push(Close);
        LockMovement(true);
        PanelMotion.Open(_window);
        Sfx.Play("ui_open", 0.7f);
    }

    private void AskLeave(bool inMatch)
    {
        ConfirmDialog.Ask(inMatch ? "離開這場對局？" : "離開這個房間？",
            inMatch ? "你的角色會被視為斷線離場，無法再回到這場對局。" : "你可以稍後再從登記簿回到這間山莊。",
            inMatch ? "確定離開" : "離開房間", "exit", ButtonStyle.Danger, BackToLooby);
    }

    private static void AskQuit()
    {
        ConfirmDialog.Ask("離開遊戲？", PhotonNetwork.InRoom ? "你會同時離開目前的房間。" : "暴風雪還在外頭等著。",
            "離開遊戲", "exit", ButtonStyle.Danger, ConnectionGuard.Quit);
    }

    /// <summary>離開房間並返回大廳（沿用舊名稱）。</summary>
    public void BackToLooby()
    {
        Close();
        ConnectionGuard.LeaveRoom();
    }

    // ---------- 分頁 ----------

    private void ShowPage(int index)
    {
        for (int i = 0; i < _tabs.Length; i++) _tabs[i].Picked = i == index;
        UiKit.Clear(_page);
        if (index == 0) BuildAudio();
        else if (index == 1) BuildDisplay();
        else BuildKeys();
    }

    private void Row(int line, string icon, string label)
    {
        float y = -16f - line * 34f;
        UiKit.At(UiKit.Icon(_page, icon), Anchor.TopLeft, UiTheme.PanelPad, y, 16f, 16f);
        UiKit.At(UiKit.Label(_page, label, UiTheme.Paper, TextAnchor.MiddleLeft), Anchor.TopLeft, 38f, y, 130f, 16f);
    }

    private void BuildAudio()
    {
        MusicPlayer mp = MusicPlayer.Instance;
        AddVolume(0, "music", "背景音樂", mp != null ? mp.MusicVolume : 0.55f, v => { if (MusicPlayer.Instance != null) MusicPlayer.Instance.SetMusicVolume(v); }, "Slider_Music");
        AddVolume(1, "speaker", "遊戲音效", mp != null ? mp.SfxVolume : 0.85f, v =>
        {
            if (MusicPlayer.Instance != null) MusicPlayer.Instance.SetSfxVolume(v);
            if (Time.unscaledTime - _lastPreview < 0.12f) return;
            _lastPreview = Time.unscaledTime;
            Sfx.Play("tick", 0.8f);
        }, "Slider_Sfx");
        Text note = UiKit.Label(_page, "語音只在討論、投票、遺言、狼人夜聊與幽靈頻道開放，\n進入這些階段後按 V 開啟或關閉麥克風。", UiTheme.PaperDim);
        UiKit.At(note, Anchor.TopLeft, UiTheme.PanelPad, -88f, 360f, 34f);
    }

    private float _lastPreview;

    private void AddVolume(int line, string icon, string label, float value, UnityEngine.Events.UnityAction<float> changed, string sliderName)
    {
        Row(line, icon, label);
        float y = -14f - line * 34f;
        Text percent = UiKit.Label(_page, Mathf.RoundToInt(value * 100f) + "%", UiTheme.Gold, TextAnchor.MiddleRight);
        UiKit.At(percent, Anchor.TopRight, -UiTheme.PanelPad, y - 2f, 38f, 16f);
        Slider s = UiKit.Slider(_page, value, v =>
        {
            percent.text = Mathf.RoundToInt(v * 100f) + "%";
            changed(v);
        }, sliderName);
        UiKit.At(s, Anchor.TopRight, -58f, y, 176f, 20f);
    }

    private void BuildDisplay()
    {
        Row(0, "screen", "全螢幕");
        PixelToggle full = UiKit.Toggle(_page, Screen.fullScreen, v =>
        {
            if (v) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            else Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            Invoke("RefreshDisplayPage", 0.25f);
        }, "Toggle_Fullscreen");
        UiKit.At(full, Anchor.TopRight, -16f, -15f, 34f, 18f);

        Row(1, "resize", "視窗大小");
        List<Vector2Int> sizes = new List<Vector2Int>();
        foreach (Vector2Int s in Sizes)
        {
            if (s.x <= Display.main.systemWidth && s.y <= Display.main.systemHeight) sizes.Add(s);
        }
        int cur = Mathf.Max(0, sizes.FindIndex(s => s.x == Screen.width && s.y == Screen.height));
        OptionPicker picker = OptionPicker.Create(_page, "Picker_Size", 168, true);
        UiKit.At(picker, Anchor.TopRight, -UiTheme.PanelPad, -46f, 168f, 24f);
        picker.SetText(Screen.width + " x " + Screen.height);
        picker.Interactable = !Screen.fullScreen && sizes.Count > 0;
        picker.OnStep = step =>
        {
            cur = (cur + step + sizes.Count) % sizes.Count;
            Screen.SetResolution(sizes[cur].x, sizes[cur].y, FullScreenMode.Windowed);
            picker.SetText(sizes[cur].x + " x " + sizes[cur].y);
        };

        Row(2, "warning", "畫面震動");
        PixelToggle shake = UiKit.Toggle(_page, ShakeEnabled, v => PlayerPrefs.SetInt(PrefShake, v ? 1 : 0), "Toggle_Shake");
        UiKit.At(shake, Anchor.TopRight, -16f, -83f, 34f, 18f);
        Row(3, "sun", "強光閃爍");
        PixelToggle flash = UiKit.Toggle(_page, FlashEnabled, v => PlayerPrefs.SetInt(PrefFlash, v ? 1 : 0), "Toggle_Flash");
        UiKit.At(flash, Anchor.TopRight, -16f, -117f, 34f, 18f);
    }

    private void RefreshDisplayPage()
    {
        if (_window != null && _tabs[1].Picked) ShowPage(1);
    }

    private static readonly string[,] Keys =
    {
        { "WASD", "移動" }, { "空白", "職業能力" },
        { "E", "開門／關門" }, { "R", "上鎖／解鎖" },
        { "T", "敲門／查看門外" }, { "B", "破門（狼人領袖）" },
        { "C", "使用電腦" }, { "F", "搬運／放下屍體" },
        { "N", "筆記本" }, { "Enter", "開啟聊天" },
        { "V", "開關麥克風" }, { "Esc", "設定／關閉面板" }
    };

    private void BuildKeys()
    {
        for (int i = 0; i < Keys.GetLength(0); i++)
        {
            float x = i % 2 == 0 ? 12f : 200f;
            float y = -9f - (i / 2) * 21f;
            RectTransform cap = UiKit.KeyCap(_page, Keys[i, 0]);
            UiKit.At(cap, Anchor.TopLeft, x, y, cap.sizeDelta.x, 16f);
            UiKit.At(UiKit.Label(_page, Keys[i, 1], UiTheme.Paper, TextAnchor.MiddleLeft), Anchor.TopLeft, x + 46f, y, 140f, 16f);
        }
        UiKit.At(UiKit.Label(_page, "滑鼠滾輪可以縮放視野。", UiTheme.PaperDim, TextAnchor.MiddleLeft), Anchor.BottomLeft, 12f, 4f, 300f, 16f);
    }
}
