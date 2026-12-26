using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 共用聊天元件：可捲動的訊息列＋輸入框＋送出按鈕。等候廳、會議、狼人夜聊、幽靈頻道與筆記本都使用同一份。
/// 玩家輸入一律以純文字顯示；新訊息進來時若使用者正在往上翻閱，不會強制捲到底。
/// </summary>
public class ChatBox : MonoBehaviour
{
    private const int MaxLines = 240;
    private const int LineGap = 2;

    public Action<string> OnSend;

    private readonly List<Text> _lines = new List<Text>();
    private readonly List<string> _raw = new List<string>();
    private ScrollRect _scroll;
    private InputField _field;
    private PixelButton _send;
    private Text _hint;
    private RectMask2D _mask;
    private bool _paper;
    private float _width = -1f;
    private float _height;
    private int _placed;   // 已排版的行數
    private int _submitFrame = -10;

    public InputField Field { get { return _field; } }
    public int Count { get { return _lines.Count; } }

    /// <summary>剛送出訊息的同一次按鍵不應再次觸發「開啟聊天」。</summary>
    public bool JustSubmitted { get { return Time.frameCount - _submitFrame <= 1; } }

    public static ChatBox Create(Transform parent, string name, string placeholder, int limit, bool paper = false, string sendIcon = "send")
    {
        RectTransform rt = UiKit.Node(parent, name);
        ChatBox box = rt.gameObject.AddComponent<ChatBox>();
        box._paper = paper;
        box._scroll = UiKit.Scroll(rt, "Log");
        UiKit.Fill(box._scroll, 0f, 0f, 0f, 28f);
        box._mask = box._scroll.viewport.GetComponent<RectMask2D>();
        box._scroll.onValueChanged.AddListener(_ => box.TrimTopLine());
        box._field = UiKit.Input(rt, placeholder, limit, "Input_" + name, _ => box.Submit());
        UiKit.BottomBar(box._field, 0f, 28f, 0f, 24f);
        box._send = UiKit.IconButton(rt, sendIcon, null, box.Submit, paper ? ButtonStyle.Paper : ButtonStyle.Teal);
        box._send.name = "Btn_Send_" + name;
        box._send.ClickSound = null;
        UiKit.At(box._send, Anchor.BottomRight, 0f, -1f, 26f, 26f);
        box._hint = UiKit.Label(rt, string.Empty, paper ? UiTheme.InkSoft : UiTheme.PaperDim, TextAnchor.MiddleCenter);
        UiKit.Fill(box._hint, 6f, 0f, 6f, 28f);
        return box;
    }

    /// <summary>尚無訊息時的說明文字。</summary>
    public string EmptyHint
    {
        set
        {
            _hint.text = value;
            _hint.enabled = _lines.Count == 0;
        }
    }

    public Color HintColor
    {
        set { _hint.color = value; }
    }

    public string Placeholder
    {
        set { ((Text)_field.placeholder).text = value; }
    }

    /// <summary>是否允許輸入（例如遺言階段只有被放逐者可以發言）。</summary>
    public bool InputEnabled
    {
        get { return _field.interactable; }
        set
        {
            if (_field.interactable == value) return;
            _field.interactable = value;
            _send.interactable = value;
            if (!value) _field.DeactivateInputField();
        }
    }

    public void Focus()
    {
        if (!_field.interactable || !isActiveAndEnabled) return;
        _field.ActivateInputField();
    }

    private void Submit()
    {
        string text = _field.text.Trim();
        _submitFrame = Time.frameCount;
        if (!_field.interactable) return;
        if (text.Length > 0)
        {
            Sfx.Play("ui_click", 0.6f);
            if (OnSend != null) OnSend(text);
            InputFeel.Refocus(_field);
        }
        else
        {
            _field.text = string.Empty;
            UiRoot.ClearSelection();
        }
    }

    // ---------- 訊息 ----------

    public void AddMessage(string sender, string message, Color nameColor)
    {
        AddRich(UiTheme.Tag(nameColor, UiKit.Plain(sender)) + "　" + UiKit.Plain(message));
    }

    public void AddNotice(string text, Color color)
    {
        AddRich(UiTheme.Tag(color, text));
    }

    public void AddRich(string rich)
    {
        bool atBottom = AtBottom;
        Text t = UiKit.Label(_scroll.content, rich, _paper ? UiTheme.InkText : UiTheme.PaperBright);
        _lines.Add(t);
        _raw.Add(rich);
        _hint.enabled = false;
        if (_lines.Count > MaxLines)
        {
            for (int i = 0; i < 20; i++) Destroy(_lines[i].gameObject);
            _lines.RemoveRange(0, 20);
            _raw.RemoveRange(0, 20);
            _placed = 0;
        }
        Arrange();
        if (atBottom) ScrollToEnd();
    }

    public void Clear()
    {
        foreach (Text t in _lines) Destroy(t.gameObject);
        _lines.Clear();
        _raw.Clear();
        _height = 0f;
        _placed = 0;
        _hint.enabled = true;
        _scroll.content.sizeDelta = Vector2.zero;
    }

    private bool AtBottom
    {
        get
        {
            float view = _scroll.viewport.rect.height;
            return _height <= view || _scroll.content.anchoredPosition.y >= _height - view - 6f;
        }
    }

    public void ScrollToEnd()
    {
        float view = _scroll.viewport.rect.height;
        _scroll.content.anchoredPosition = new Vector2(0f, Mathf.Max(0f, _height - view));
        TrimTopLine();
    }

    /// <summary>頂端只露出半截的那一行整行收起，捲動時文字以「行」為單位出現。</summary>
    private void TrimTopLine()
    {
        float top = _scroll.content.anchoredPosition.y, pad = 0f;
        for (int i = 0; i < _placed && i < _lines.Count; i++)
        {
            RectTransform rt = _lines[i].rectTransform;
            float y = -rt.anchoredPosition.y, h = rt.sizeDelta.y;
            if (y + h <= top + 0.5f) continue;
            if (y >= top - 0.5f) break;
            int rows = 1;
            foreach (char c in _lines[i].text) if (c == '\n') rows++;
            float row = h / rows;
            pad = Mathf.Min(h, Mathf.Ceil((top - y) / row) * row) - (top - y);
            break;
        }
        if (!Mathf.Approximately(_mask.padding.w, pad)) _mask.padding = new Vector4(0f, 0f, 0f, pad);
    }

    private void Arrange()
    {
        float w = Mathf.Floor(_scroll.viewport.rect.width) - 3f;
        if (w < 20f) return;
        if (!Mathf.Approximately(w, _width))
        {
            _width = w;
            _placed = 0;
        }
        if (_placed == 0) _height = 0f;
        int from = _placed;
        _placed = _lines.Count;
        for (int i = from; i < _lines.Count; i++)
        {
            int h = UiKit.Flow(_lines[i], _raw[i], w);
            UiKit.At(_lines[i], Anchor.TopLeft, 2f, -_height, w, h);
            _height += h + LineGap;
        }
        _scroll.content.sizeDelta = new Vector2(0f, _height);
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_scroll == null || _lines.Count == 0) return;
        bool atBottom = AtBottom;
        Arrange();
        if (atBottom) ScrollToEnd();
    }

    private void OnEnable()
    {
        if (_scroll == null) return;
        Arrange();
        ScrollToEnd();
    }
}
