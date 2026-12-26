using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 階段提示橫幅：約 1.6 秒，不擋操作。夜晚與白天為平靜的展開，會議與投票加上奔流的速度線營造急迫感。
/// </summary>
public class PhaseSplash : MonoBehaviour
{
    private const float Height = 60f;

    private RectTransform _band;
    private Image _bandImage;
    private RectTransform _lines;
    private CanvasGroup _linesGroup;
    private CanvasGroup _text;
    private RectTransform _content;
    private Image _icon;
    private Text _title;
    private Text _subtitle;
    private Coroutine _run;

    public static PhaseSplash Create(RectTransform root)
    {
        PhaseSplash s = root.gameObject.AddComponent<PhaseSplash>();
        UiKit.Group(root).blocksRaycasts = false;
        s._bandImage = UiKit.Img(root, WhArt.Ui("band"), "Band");
        s._band = (RectTransform)s._bandImage.transform;
        RectTransform mask = UiKit.Fill(UiKit.Node(s._band, "Mask"), 0f, 5f, 0f, 5f);
        mask.gameObject.AddComponent<RectMask2D>();
        s._lines = UiKit.Node(mask, "Lines");
        s._linesGroup = UiKit.Group(s._lines);
        for (int i = 0; i < 16; i++)
        {
            Image img = UiKit.Img(s._lines, WhArt.Ui("speedlines"), "Line" + i);
            UiKit.At(img, Anchor.TopLeft, (i % 8) * 128f + (i >= 8 ? 64f : 0f), i >= 8 ? -32f : 0f, 128f, 32f);
            img.type = Image.Type.Tiled;
        }
        s._content = UiKit.Node(root, "Content");
        s._text = UiKit.Group(s._content);
        s._icon = UiKit.Icon(s._content, "moon");
        s._title = UiKit.Outlined(UiKit.Label(s._content, string.Empty, UiTheme.Ribbon, TextAnchor.MiddleCenter, UiTheme.Title, "Title"));
        s._title.horizontalOverflow = HorizontalWrapMode.Overflow;
        s._subtitle = UiKit.Outlined(UiKit.Label(s._content, string.Empty, UiTheme.Paper, TextAnchor.MiddleCenter, UiTheme.Body, "Subtitle"));
        s._subtitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        s.Show(false);
        return s;
    }

    private void Show(bool on)
    {
        _bandImage.gameObject.SetActive(on);
        _content.gameObject.SetActive(on);
    }

    public void Play(string icon, string title, string subtitle, Color accent, bool rush, float hold = 1.3f)
    {
        if (_run != null) StopCoroutine(_run);
        _run = StartCoroutine(Run(icon, title, subtitle, accent, rush, hold));
    }

    public void Cancel()
    {
        if (_run != null) StopCoroutine(_run);
        _run = null;
        Show(false);
    }

    private IEnumerator Run(string icon, string title, string subtitle, Color accent, bool rush, float hold)
    {
        const float open = 0.16f, close = 0.16f;
        Show(true);
        float width = Mathf.Min(UiRoot.Size.x + 60f, 640f);
        float y = Mathf.Round(UiRoot.Size.y * 0.14f);
        UiKit.At(_content, Anchor.Center, 0f, y, width, Height);
        _title.text = title;
        _title.color = accent;
        _subtitle.text = subtitle;
        UiKit.SetSprite(_icon, WhArt.Icon(icon));
        int tw = UiKit.TextWidth(title, UiTheme.Title);
        UiKit.At(_title, Anchor.Center, 10f, 8f, tw + 4, 30f);
        UiKit.At(_icon, Anchor.Center, 10f - tw / 2 - 16f, 8f, 16f, 16f);
        UiKit.At(_subtitle, Anchor.Center, 0f, -14f, width, 16f);
        UiKit.At(_lines, Anchor.TopLeft, 0f, 0f, 1024f, 64f);
        _linesGroup.alpha = rush ? 0.32f : 0f;

        float total = open + hold + close;
        for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
        {
            float k = t < open ? UiTheme.EaseOut(t / open) : t > open + hold ? 1f - UiTheme.EaseIn((t - open - hold) / close) : 1f;
            UiKit.At(_band, Anchor.Center, 0f, y, width, Mathf.Max(12f, Mathf.Round(Height * k * 0.5f) * 2f));
            _bandImage.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 1.4f));
            _text.alpha = Mathf.Clamp01((k - 0.35f) / 0.65f);
            float slide = t < open ? -16f * (1f - k) : t > open + hold ? 16f * (1f - k) : 0f;
            _content.anchoredPosition = new Vector2(Mathf.Round(slide), y);
            _lines.anchoredPosition = new Vector2(-Mathf.Round(Mathf.Repeat(t * 620f, 128f)), 0f);
            yield return null;
        }
        Show(false);
        _run = null;
    }
}
