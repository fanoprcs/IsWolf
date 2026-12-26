using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 名牌：小型像素標牌＋單行名字，寬度依實際字寬計算（中英文混排皆正確），過長以省略號截斷。
/// 等候廳與場景中的角色共用同一種樣式；自己的名字以暖色標牌區分。
/// </summary>
public class NameTag : MonoBehaviour
{
    public const int MaxWidth = 108;

    private Image _plate;
    private Image _icon;
    private Text _label;
    private string _raw;
    private string _iconName;
    private bool _self;

    public float Width { get; private set; }

    public static NameTag Create(Transform parent, string objectName = "NameTag")
    {
        RectTransform rt = UiKit.Node(parent, objectName);
        NameTag tag = rt.gameObject.AddComponent<NameTag>();
        tag._plate = UiKit.Fill(UiKit.Img(rt, WhArt.Ui("nameplate"), "Plate"));
        tag._label = UiKit.Label(rt, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleCenter);
        tag._label.horizontalOverflow = HorizontalWrapMode.Overflow;
        tag._icon = UiKit.Icon(rt, "crown");
        tag._icon.enabled = false;
        rt.pivot = new Vector2(0.5f, 0.5f);
        return tag;
    }

    /// <summary>設定內容；相同內容不會重建版面。</summary>
    public void Set(string displayName, string icon, bool self, Color color)
    {
        _label.color = color;
        if (_raw == displayName && _iconName == icon && _self == self) return;
        _raw = displayName;
        _iconName = icon;
        _self = self;
        UiKit.SetSprite(_plate, WhArt.Ui(self ? "nameplate_self" : "nameplate"));
        _label.text = UiKit.Ellipsis(UiKit.Plain(displayName), MaxWidth);
        int text = UiKit.TextWidth(_label.text);
        bool hasIcon = !string.IsNullOrEmpty(icon);
        _icon.enabled = hasIcon;
        if (hasIcon) _icon.sprite = WhArt.Icon(icon);
        int w = (text + 10 + (hasIcon ? 16 : 0) + 1) & ~1;
        ((RectTransform)transform).sizeDelta = new Vector2(w, 16f);
        UiKit.At(_label, Anchor.Center, hasIcon ? 8f : 0f, 0f, text + 2, 16f);
        if (hasIcon) UiKit.At(_icon, Anchor.Left, 3f, 0f, 16f, 16f);
        Width = w;
    }
}

/// <summary>
/// 對話泡泡：出現在說話者頭頂，數秒後淡出。
/// 尾巴固定指向說話者；多人同時說話時本體左右錯開，並保持在畫面內。
/// </summary>
public class SpeechBubble : MonoBehaviour
{
    private const int MaxTextWidth = 132;

    private RectTransform _box;
    private Text _text;
    private CanvasGroup _group;
    private float _until;
    private float _shift;
    private float _goal;
    private bool _fresh;

    /// <summary>尾巴所在位置（介面像素），由擁有者在呼叫 Spread 前填入。</summary>
    public Vector2 Anchor { get; set; }
    public bool Showing { get { return Time.unscaledTime < _until; } }

    public static SpeechBubble Create(Transform parent)
    {
        RectTransform rt = UiKit.Node(parent, "Bubble");
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = Vector2.zero;
        SpeechBubble b = rt.gameObject.AddComponent<SpeechBubble>();
        b._box = UiKit.Node(rt, "Box");
        b._box.anchorMin = b._box.anchorMax = b._box.pivot = new Vector2(0.5f, 0f);
        UiKit.Fill(UiKit.Img(b._box, WhArt.Ui("bubble"), "Paper"));
        b._text = UiKit.Label(b._box, string.Empty, UiTheme.InkText);
        Image tail = UiKit.Img(rt, WhArt.Ui("bubble_tail"), "Tail");
        UiKit.At(tail, global::Anchor.Bottom, 0f, -5f, 9f, 7f);
        b._group = UiKit.Group(rt);
        b._group.blocksRaycasts = false;
        rt.gameObject.SetActive(false);
        return b;
    }

    public void Say(string message)
    {
        string text = UiKit.Plain(message);
        int one = UiKit.TextWidth(text);
        int w = Mathf.Min(MaxTextWidth, one + 2);
        int h = UiKit.Flow(_text, text, w);
        // 最多三行，超出以省略號結尾（完整內容仍在聊天記錄）
        while (h > 50 && text.Length > 4)
        {
            text = text.Substring(0, text.Length - 2);
            h = UiKit.Flow(_text, text + "…", w);
        }
        _box.sizeDelta = new Vector2((w + 17) & ~1, (h + 11) & ~1);
        UiKit.Fill(_text, 8f, 5f, 6f, 4f);
        _fresh = !Showing;
        if (_fresh)
        {
            _shift = 0f;
            _box.anchoredPosition = Vector2.zero;
        }
        _until = Time.unscaledTime + 2.4f + message.Length * 0.09f;
        gameObject.SetActive(true);
    }

    private void Update()
    {
        float left = _until - Time.unscaledTime;
        if (left <= 0f)
        {
            gameObject.SetActive(false);
            return;
        }
        _group.alpha = Mathf.Clamp01(left / 0.25f);
    }

    private float Limit(float shift, float minX, float maxX, Rect? avoid)
    {
        float half = _box.sizeDelta.x * 0.5f, reach = half - 9f;
        // 高度會碰到右上角的面板時，改以面板左緣為界
        if (avoid.HasValue && Anchor.y + _box.sizeDelta.y > avoid.Value.yMin) maxX = Mathf.Min(maxX, avoid.Value.xMin);
        shift = Mathf.Max(minX + half - Anchor.x, Mathf.Min(maxX - half - Anchor.x, shift));
        return Mathf.Clamp(shift, -reach, reach);
    }

    /// <summary>把同時顯示的泡泡左右推開並留在 minX..maxX 之內，也不躲到 avoid（右上角的面板）後面（介面像素）。</summary>
    public static void Spread(List<SpeechBubble> bubbles, float minX, float maxX, Rect? avoid = null)
    {
        bubbles.Sort(ByAnchor);
        foreach (SpeechBubble b in bubbles) b._goal = b.Limit(0f, minX, maxX, avoid);
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < bubbles.Count; i++)
            {
                for (int j = i + 1; j < bubbles.Count; j++)
                {
                    SpeechBubble a = bubbles[i], b = bubbles[j];
                    if (a.Anchor.y >= b.Anchor.y + b._box.sizeDelta.y || b.Anchor.y >= a.Anchor.y + a._box.sizeDelta.y) continue;
                    float overlap = a.Anchor.x + a._goal + a._box.sizeDelta.x * 0.5f + 3f - (b.Anchor.x + b._goal - b._box.sizeDelta.x * 0.5f);
                    if (overlap <= 0f) continue;
                    a._goal = a.Limit(a._goal - overlap * 0.5f, minX, maxX, avoid);
                    b._goal = b.Limit(b._goal + overlap * 0.5f, minX, maxX, avoid);
                }
            }
        }
        foreach (SpeechBubble b in bubbles)
        {
            b._shift = b._fresh ? b._goal : Mathf.MoveTowards(b._shift, b._goal, Time.unscaledDeltaTime * 260f);
            b._fresh = false;
            b._box.anchoredPosition = new Vector2(Mathf.Round(b._shift), 0f);
        }
    }

    private static readonly System.Comparison<SpeechBubble> ByAnchor = (a, b) => a.Anchor.x.CompareTo(b.Anchor.x);
}
