using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主選單：雪夜中的山莊、標準字與四個入口（開始、說明、設定、離開）。
/// 連線流程交由 ConnectionGuard 處理，載入、失敗與重試都有完整畫面。
/// </summary>
public class StartScene_Manager : UiScreen
{
    private RectTransform _root;
    private RectTransform _logo;
    private RectTransform _menu;
    private Text _tagline;
    private Image _version;

    private void Start()
    {
        EscapeStack.Clear();
        ToastLayer.TopOffset = 12;
        MenuBackdrop.Set(BackdropMode.Title, ScreenFx.Covered);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.PlayLobbyMusic();

        _root = NewRoot(UiLayer.Hud, "Title");
        Image logo = UiKit.Img(_root, WhArt.Background("logo"), "Logo");
        _logo = (RectTransform)logo.transform;
        _tagline = UiKit.Outlined(UiKit.Label(_root, "暴風雪封山的夜裡，有人不是人。", UiTheme.Ribbon, TextAnchor.MiddleLeft));
        _tagline.horizontalOverflow = HorizontalWrapMode.Overflow;

        _menu = UiKit.Node(_root, "Menu");
        AddEntry(0, ButtonStyle.Primary, "開始遊戲", "door_open", OnClickStart, "Btn_Start");
        AddEntry(1, ButtonStyle.Secondary, "山莊指南", "help", GuidePanel.Open, "Btn_Guide");
        AddEntry(2, ButtonStyle.Secondary, "設定", "gear", Settings.Open, "Btn_Settings");
        AddEntry(3, ButtonStyle.Secondary, "離開遊戲", "exit", QuitGame, "Btn_Quit");

        // 左下角可能是雪地也可能是樹影，因此襯上與其他畫面相同的小標牌
        string version = "1–9 人多人推理生存　v" + Application.version;
        _version = UiKit.Panel(_root, "panel_hud", "Version", false);
        _version.rectTransform.sizeDelta = new Vector2((UiKit.TextWidth(version) + 17) & ~1, 22f);
        UiKit.Fill(UiKit.Label(_version.transform, version, UiTheme.PaperDim, TextAnchor.MiddleCenter));

        Layout();
        for (int i = 0; i < _menu.childCount; i++)
        {
            PanelMotion.Open((RectTransform)_menu.GetChild(i), -14f, 0f, 0.18f + i * 0.06f);
        }
        PanelMotion.Open(_logo, 0f, 12f, 0.42f);
        SceneFlow.Ready();
    }

    private void AddEntry(int index, ButtonStyle style, string label, string icon, UnityEngine.Events.UnityAction action, string objectName)
    {
        PixelButton b = UiKit.Button(_menu, style, label, icon, action, objectName);
        UiKit.At(b, Anchor.TopLeft, 0f, -(index == 0 ? 0f : 8f + index * 31f), index == 0 ? 168f : 144f, index == 0 ? 32f : 26f);
        if (index == 0) b.ClickSound = "ui_confirm";
    }

    protected override void Layout()
    {
        if (_root == null) return;
        Vector2Int size = UiRoot.Size;
        float x = Mathf.Max(20f, Mathf.Round(size.x * 0.055f));
        float top = Mathf.Round((size.y - 278f) * 0.5f);
        UiKit.At(_logo, Anchor.TopLeft, x - 6f, -top, 226f, 84f);
        PanelMotion.SetHome(_logo, _logo.anchoredPosition);
        UiKit.At(_tagline, Anchor.TopLeft, x + 2f, -top - 86f, 240f, 16f);
        UiKit.At(_menu, Anchor.TopLeft, x, -top - 122f, 170f, 150f);
        UiKit.At(_version, Anchor.BottomLeft, UiTheme.Pad, UiTheme.Pad, _version.rectTransform.sizeDelta.x, 22f);
    }

    public void OnClickStart()
    {
        ConnectionGuard.Connect();
    }

    public void QuitGame()
    {
        ConnectionGuard.Quit();
    }
}
