using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 客房電腦的終端機畫面：米白機殼、綠色螢光幕。文字無字數限制，只有連線中的夜晚可以輸入。
/// </summary>
public class TerminalPanel : MonoBehaviour
{
    private static readonly Color Bright = UiTheme.Hex("dcffc8");
    private static readonly Color Green = UiTheme.Hex("8ff08a");
    private static readonly Color Dim = UiTheme.Hex("4fb870");

    private static TerminalPanel _current;

    private ComputerBehavior _pc;
    private RectTransform _window;
    private ChatBox _chat;
    private Text _status;
    private Image _led;
    private Image _beam;
    private int _shown = -1;
    private int _mode = -1;

    public static void Open(ComputerBehavior pc)
    {
        if (_current != null) Close(_current._pc);
        RectTransform root = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Panel), "TerminalPanel"));
        _current = root.gameObject.AddComponent<TerminalPanel>();
        _current.Build(root, pc);
    }

    public static void Refresh(ComputerBehavior pc)
    {
        if (_current != null && _current._pc == pc) _current.Sync();
    }

    public static void Close(ComputerBehavior pc)
    {
        if (_current == null || _current._pc != pc) return;
        EscapeStack.Remove(pc.CloseComputerPanel);
        RectTransform root = (RectTransform)_current.transform;
        _current = null;
        Sfx.Play("ui_close", 0.6f);
        PanelMotion.Close(root, true, 0f, -4f, 0.1f);
    }

    /// <summary>離開對局時無條件關閉。</summary>
    public static void CloseAny()
    {
        if (_current == null) return;
        if (_current._pc != null) EscapeStack.Remove(_current._pc.CloseComputerPanel);
        Destroy(_current.gameObject);
        _current = null;
    }

    private void Build(RectTransform root, ComputerBehavior pc)
    {
        _pc = pc;
        int w = Mathf.Min(UiRoot.Size.x - 60, 400), h = Mathf.Min(UiRoot.Size.y - 84, 250);
        Image shell = UiKit.Img(root, WhArt.Ui("crt_bezel"), "Terminal", true);
        _window = UiKit.At((RectTransform)shell.transform, Anchor.Center, 0f, 4f, w, h);
        _window.gameObject.AddComponent<ToastLayer.CenterWindow>();

        RectTransform screen = UiKit.Fill(UiKit.Node(_window, "Screen"), 13f, 13f, 13f, 27f);
        // 機殼下緣留出較寬的面板放銘牌與電源燈
        Image face = UiKit.Img(screen, WhArt.Ui("crt_lines"), "ScanLines");
        face.type = Image.Type.Tiled;
        UiKit.Fill(face);

        _status = UiKit.Label(screen, string.Empty, Green, TextAnchor.MiddleLeft, UiTheme.Body, "Status");
        UiKit.TopBar(_status, 6f, 6f, -3f, 16f);
        UiKit.TopBar(UiKit.Solid(screen, UiTheme.WithAlpha(Dim, 0.55f), "Rule"), 5f, 5f, -20f, 1f);

        _chat = ChatBox.Create(screen, "Terminal", "輸入訊息，按 Enter 送出", 0);
        UiKit.Fill(_chat, 6f, 24f, 5f, 5f);
        _chat.OnSend = text => _pc.SendMessageToPeer(text);
        _chat.HintColor = Dim;
        Restyle(_chat.Field);

        Text brand = UiKit.Label(_window, "山莊內線終端機　" + (pc.computerKey + 1) + " 號房", UiTheme.InkSoft, TextAnchor.MiddleLeft);
        UiKit.At(brand, Anchor.BottomLeft, 14f, 4f, 240f, 16f);
        _led = UiKit.Img(_window, WhArt.Ui("crt_led"), "Led");
        UiKit.At(_led, Anchor.BottomRight, -16f, 8f, 7f, 7f);

        PixelButton close = UiKit.IconButton(_window, "cross", null, pc.CloseComputerPanel, ButtonStyle.Danger);
        close.name = "Btn_Close";
        UiKit.At(close, Anchor.TopRight, 5f, 5f, 24f, 24f);

        _beam = UiKit.Solid(screen, Bright, "Beam");
        UiKit.Fill(_beam);
        EscapeStack.Push(pc.CloseComputerPanel);
        PanelMotion.Open(_window, 0f, -6f);
        StartCoroutine(PowerOn((RectTransform)_beam.transform, screen));
        Sync();
        if (pc.mode == 1) _chat.Focus();
    }

    private static void Restyle(InputField field)
    {
        Image bg = field.GetComponent<Image>();
        UiKit.SetSprite(bg, WhArt.Ui("crt_input_normal"));
        field.spriteState = new SpriteState
        {
            highlightedSprite = WhArt.Ui("crt_input_hover"),
            pressedSprite = WhArt.Ui("crt_input_focus"),
            selectedSprite = WhArt.Ui("crt_input_focus"),
            disabledSprite = WhArt.Ui("crt_input_disabled")
        };
        field.textComponent.color = Bright;
        field.placeholder.color = UiTheme.WithAlpha(Dim, 0.85f);
        field.caretColor = Green;
        field.selectionColor = UiTheme.WithAlpha(Dim, 0.45f);
    }

    /// <summary>映像管開機：一道亮線向上下展開。</summary>
    private IEnumerator PowerOn(RectTransform beam, RectTransform screen)
    {
        const float open = 0.13f, fade = 0.16f;
        float half = screen.rect.height * 0.5f;
        for (float t = 0f; t < open; t += Time.unscaledDeltaTime)
        {
            float inset = Mathf.Round(half * (1f - UiTheme.EaseIn(t / open)));
            UiKit.Fill(beam, 0f, Mathf.Min(inset, half - 1f), 0f, Mathf.Min(inset, half - 1f));
            _beam.color = UiTheme.WithAlpha(Bright, 0.9f);
            yield return null;
        }
        UiKit.Fill(beam);
        for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
        {
            _beam.color = UiTheme.WithAlpha(Bright, 0.7f * (1f - t / fade));
            yield return null;
        }
        _beam.enabled = false;
    }

    private void Sync()
    {
        if (_mode != _pc.mode)
        {
            _mode = _pc.mode;
            _shown = -1;
            bool on = _mode == 1;
            _chat.InputEnabled = on;
            _status.text = !on ? "＞ 離線" : _pc.belongsToEngineer ? "＞ 已連線：" + (_pc.connectedKey + 1) + " 號房電腦" : "＞ 已連線：來源不明的加密頻道";
            _status.color = on ? Green : Dim;
            _led.color = on ? Color.white : new Color(0.45f, 0.42f, 0.4f, 1f);
            _chat.EmptyHint = "尚未建立連線。\n夜裡，工程師能從自己房間的電腦\n連線到其他客房，與螢幕前的人交談。";
            _chat.Placeholder = on ? "輸入訊息，按 Enter 送出" : "離線中";
        }
        if (_shown > _pc.History.Count || _shown < 0)
        {
            _chat.Clear();
            _shown = 0;
        }
        for (; _shown < _pc.History.Count; _shown++)
        {
            TerminalLine line = _pc.History[_shown];
            Color c = line.Type == TerminalLine.Kind.System ? Dim : line.Type == TerminalLine.Kind.Mine ? Green : Bright;
            _chat.AddRich(UiTheme.Tag(c, UiKit.Plain(line.Sender) + "＞" + UiKit.Plain(line.Text)));
        }
    }

    private void Update()
    {
        if (_pc == null)
        {
            _current = null;
            Destroy(gameObject);
            return;
        }
        if (_mode != _pc.mode) Sync();
        // 螢光幕的細微亮度起伏
        _status.enabled = _mode != 1 || Mathf.Repeat(Time.unscaledTime, 6f) > 0.05f;
    }
}
