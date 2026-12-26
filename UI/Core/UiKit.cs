using System;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>九個對齊錨點。</summary>
public enum Anchor
{
    TopLeft, Top, TopRight,
    Left, Center, Right,
    BottomLeft, Bottom, BottomRight
}

/// <summary>
/// 咆哮山莊介面元件庫：所有畫面都只用這裡的工廠方法組成（面板、按鈕、文字、輸入框、滑桿、捲動區…）。
/// 座標單位為介面像素，尺寸與位置一律取整；素材、字級、顏色皆來自 UiTheme 與 ui 圖集。
/// </summary>
public static class UiKit
{
    // ---------- 版面 ----------

    public static RectTransform Node(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static Vector2 AnchorPoint(Anchor a)
    {
        int i = (int)a;
        return new Vector2((i % 3) * 0.5f, 1f - (i / 3) * 0.5f);
    }

    /// <summary>以錨點放置：x 向右、y 向上為正（貼齊右側／上側時請用負值往內縮）。</summary>
    public static T At<T>(T target, Anchor a, float x, float y, float w, float h) where T : Component
    {
        RectTransform rt = (RectTransform)target.transform;
        Vector2 p = AnchorPoint(a);
        rt.anchorMin = rt.anchorMax = rt.pivot = p;
        rt.sizeDelta = new Vector2(Mathf.Round(w), Mathf.Round(h));
        rt.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(y));
        return target;
    }

    /// <summary>填滿父物件並內縮（左、上、右、下）。</summary>
    public static T Fill<T>(T target, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f) where T : Component
    {
        RectTransform rt = (RectTransform)target.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        return target;
    }

    /// <summary>橫向填滿、固定高度，貼齊上緣（y 為距離上緣的位移，向下為負）。</summary>
    public static T TopBar<T>(T target, float left, float right, float y, float h) where T : Component
    {
        RectTransform rt = (RectTransform)target.transform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, y - h);
        rt.offsetMax = new Vector2(-right, y);
        return target;
    }

    public static T BottomBar<T>(T target, float left, float right, float y, float h) where T : Component
    {
        RectTransform rt = (RectTransform)target.transform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, y);
        rt.offsetMax = new Vector2(-right, y + h);
        return target;
    }

    public static CanvasGroup Group(Component target)
    {
        CanvasGroup g = target.GetComponent<CanvasGroup>();
        return g != null ? g : target.gameObject.AddComponent<CanvasGroup>();
    }

    // ---------- 圖像 ----------

    public static Image Img(Transform parent, Sprite sprite, string name = "Image", bool raycast = false)
    {
        Image img = Node(parent, name).gameObject.AddComponent<Image>();
        SetSprite(img, sprite);
        img.raycastTarget = raycast;
        if (sprite != null) ((RectTransform)img.transform).sizeDelta = sprite.rect.size;
        return img;
    }

    public static void SetSprite(Image img, Sprite sprite)
    {
        img.sprite = sprite;
        img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
        img.enabled = sprite != null;
    }

    public static Image Icon(Transform parent, string icon, string name = "Icon")
    {
        return Img(parent, WhArt.Icon(icon), name);
    }

    public static Image Solid(Transform parent, Color color, string name = "Solid", bool raycast = false)
    {
        Image img = Img(parent, WhArt.Ui("white"), name, raycast);
        img.type = Image.Type.Simple;
        img.color = color;
        return img;
    }

    /// <summary>面板：wood 主視窗、paper 紙張、dark／hud 半透明底、inset 內凹區。</summary>
    public static Image Panel(Transform parent, string sprite, string name = "Panel", bool raycast = true)
    {
        return Img(parent, WhArt.Ui(sprite), name, raycast);
    }

    // ---------- 文字 ----------

    public static Text Label(Transform parent, string text, Color color, TextAnchor align = TextAnchor.UpperLeft, int size = UiTheme.Body, string name = "Text")
    {
        Text t = Node(parent, name).gameObject.AddComponent<Text>();
        t.font = WhArt.PixelFont;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.text = text;
        t.lineSpacing = UiTheme.LineSpacing;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.supportRichText = true;
        return t;
    }

    /// <summary>疊在場景上的文字：加一圈像素描邊確保任何背景都讀得清楚。</summary>
    public static Text Outlined(Text t, Color? outline = null)
    {
        PixelOutline o = t.gameObject.AddComponent<PixelOutline>();
        o.OutlineColor = outline ?? UiTheme.Ink;
        return t;
    }

    /// <summary>單行文字：過長時以省略號截斷（以實際像素寬度計算）。</summary>
    public static string Ellipsis(string text, int maxWidth, int size = UiTheme.Body)
    {
        if (string.IsNullOrEmpty(text) || TextWidth(text, size) <= maxWidth) return text;
        int dots = TextWidth("…", size);
        for (int n = text.Length - 1; n > 0; n--)
        {
            string cut = text.Substring(0, n);
            if (TextWidth(cut, size) + dots <= maxWidth) return cut + "…";
        }
        return "…";
    }

    /// <summary>把玩家／房間名稱放進固定寬度：放不下時截斷，並讓 hover 目標以 Tooltip 顯示完整名稱。</summary>
    public static void FitName(Text label, string name, int maxWidth, Component hover)
    {
        string full = Plain(name), shown = Ellipsis(full, maxWidth, label.fontSize);
        label.text = shown;
        TooltipTrigger tip = hover.GetComponent<TooltipTrigger>();
        if (tip == null)
        {
            if (shown == full) return;
            tip = hover.gameObject.AddComponent<TooltipTrigger>();
        }
        tip.Text = shown == full ? string.Empty : full;
    }

    /// <summary>玩家輸入的文字一律當純文字顯示，不解析 Rich Text 標籤。</summary>
    public static string Plain(string text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : text.Replace('<', '＜').Replace('>', '＞');
    }

    public static int TextWidth(string text, int size = UiTheme.Body)
    {
        Font f = WhArt.PixelFont;
        f.RequestCharactersInTexture(text, size);
        int w = 0;
        foreach (char c in text)
        {
            CharacterInfo info;
            if (f.GetCharacterInfo(c, out info, size)) w += info.advance;
        }
        return w;
    }

    private const string NoLineStart = "、。，．；：！？）」』】》〉…—～％・,.!?;:)]}%／";
    private const string NoLineEnd = "（「『【《〈([{";

    /// <summary>
    /// 中文排版斷行：標點不會落在行首、開括號不會落在行尾、英文單字與「數字＋量詞」不拆開。
    /// 支援 Rich Text 標籤（標籤不計入寬度）。
    /// </summary>
    public static string Wrap(string text, int width, int size = UiTheme.Body)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        Font f = WhArt.PixelFont;
        f.RequestCharactersInTexture(text, size);
        StringBuilder done = new StringBuilder(text.Length + 8);
        StringBuilder unit = new StringBuilder();
        int line = 0, unitWidth = 0;
        char prev = '\0', solid = '\0';
        for (int i = 0; i <= text.Length; i++)
        {
            char c = i < text.Length ? text[i] : '\n';
            int close = c == '<' ? text.IndexOf('>', i) : -1;
            if (close > 0)
            {
                unit.Append(text, i, close - i + 1);
                i = close;
                continue;
            }
            bool latin = c < 0x2000 && c != ' ', digitUnit = char.IsDigit(solid) && c > 0x2E00;
            bool glued = prev == '\0' || c == ' ' || NoLineStart.IndexOf(c) >= 0 || NoLineEnd.IndexOf(solid) >= 0 || digitUnit || (latin && prev < 0x2000 && prev != ' ');
            if (c == '\n' || !glued)
            {
                if (line > 0 && line + unitWidth > width)
                {
                    done.Append('\n');
                    line = 0;
                }
                done.Append(unit);
                line += unitWidth;
                unit.Length = 0;
                unitWidth = 0;
            }
            if (c == '\n')
            {
                if (i < text.Length) done.Append('\n');
                line = 0;
                prev = solid = '\0';
                continue;
            }
            CharacterInfo info;
            if (f.GetCharacterInfo(c, out info, size)) unitWidth += info.advance;
            unit.Append(c);
            prev = c;
            if (c != ' ') solid = c;
        }
        return done.ToString();
    }

    /// <summary>以指定寬度排版段落並回傳所需高度；raw 為未斷行的原文。</summary>
    public static int Flow(Text t, string raw, float width)
    {
        t.text = Wrap(raw, Mathf.FloorToInt(width), t.fontSize);
        TextGenerationSettings s = t.GetGenerationSettings(new Vector2(width, 0f));
        s.scaleFactor = 1f;
        return Mathf.CeilToInt(t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, s));
    }

    /// <summary>放不下一行的句子優先在標點後換行，並讓最長的一行盡量短，避免最後一行只剩一兩個字。</summary>
    public static string BreakAtPunctuation(string text, int width, int size = UiTheme.Body)
    {
        if (string.IsNullOrEmpty(text) || TextWidth(text, size) <= width) return text;
        int best = -1, bestWidth = int.MaxValue;
        for (int i = 0; i < text.Length - 1; i++)
        {
            if ("，。！？；、".IndexOf(text[i]) < 0) continue;
            int longest = Mathf.Max(TextWidth(text.Substring(0, i + 1), size), TextWidth(text.Substring(i + 1), size));
            if (longest > width || longest >= bestWidth) continue;
            best = i;
            bestWidth = longest;
        }
        return best < 0 ? text : text.Substring(0, best + 1) + "\n" + text.Substring(best + 1);
    }

    public static int Flow(Text t, float width)
    {
        return Flow(t, t.text, width);
    }

    // ---------- 按鈕 ----------

    public static PixelButton Button(Transform parent, ButtonStyle style, string label, string icon, UnityAction onClick, string name = null)
    {
        RectTransform rt = Node(parent, name ?? "Btn_" + label);
        PixelButton b = rt.gameObject.AddComponent<PixelButton>();
        b.Build(style, label, icon);
        if (onClick != null) b.onClick.AddListener(onClick);
        return b;
    }

    /// <summary>僅圖示的小按鈕（附 Tooltip 與快捷鍵提示）。</summary>
    public static PixelButton IconButton(Transform parent, string icon, string tooltip, UnityAction onClick, ButtonStyle style = ButtonStyle.Secondary)
    {
        PixelButton b = Button(parent, style, null, icon, onClick, "Icon_" + icon);
        ((RectTransform)b.transform).sizeDelta = new Vector2(26f, 26f);
        if (!string.IsNullOrEmpty(tooltip)) b.gameObject.AddComponent<TooltipTrigger>().Text = tooltip;
        return b;
    }

    /// <summary>可點擊的圖塊（玩家卡、房間卡、列表列）：傳入 normal/hover/selected/disabled 的素材前綴。</summary>
    public static PixelButton Tile(Transform parent, string spritePrefix, UnityAction onClick, string name)
    {
        RectTransform rt = Node(parent, name);
        PixelButton b = rt.gameObject.AddComponent<PixelButton>();
        b.BuildTile(spritePrefix);
        if (onClick != null) b.onClick.AddListener(onClick);
        return b;
    }

    // ---------- 鍵帽 ----------

    public static RectTransform KeyCap(Transform parent, string key, bool enabled = true)
    {
        int w = Mathf.Max(16, TextWidth(key) + 8);
        if ((w & 1) == 1) w++;
        Image cap = Img(parent, WhArt.Ui(enabled ? "keycap" : "keycap_disabled"), "Key_" + key);
        RectTransform rt = (RectTransform)cap.transform;
        rt.sizeDelta = new Vector2(w, 16f);
        Text t = Label(rt, key, enabled ? UiTheme.InkText : UiTheme.Disabled, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fill(t, 0f, 0f, 0f, 3f);
        return rt;
    }

    // ---------- 輸入框 ----------

    public static InputField Input(Transform parent, string placeholder, int limit, string name, UnityAction<string> onSubmit = null)
    {
        Image bg = Img(parent, WhArt.Ui("input_normal"), name, true);
        InputField field = bg.gameObject.AddComponent<InputField>();
        RectTransform clip = Fill(Node(bg.transform, "Clip"), 7f, 2f, 7f, 2f);
        clip.gameObject.AddComponent<RectMask2D>();

        Text text = Label(clip, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft);
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fill(text);
        Text ph = Label(clip, placeholder, UiTheme.Placeholder, TextAnchor.MiddleLeft, UiTheme.Body, "Placeholder");
        ph.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fill(ph);

        field.targetGraphic = bg;
        field.textComponent = text;
        field.placeholder = ph;
        field.characterLimit = limit;
        field.lineType = InputField.LineType.SingleLine;
        field.customCaretColor = true;
        field.caretColor = UiTheme.Amber;
        field.caretWidth = 1;
        field.selectionColor = UiTheme.WithAlpha(UiTheme.Amber, 0.35f);
        field.transition = Selectable.Transition.SpriteSwap;
        field.spriteState = new SpriteState
        {
            highlightedSprite = WhArt.Ui("input_hover"),
            pressedSprite = WhArt.Ui("input_focus"),
            selectedSprite = WhArt.Ui("input_focus"),
            disabledSprite = WhArt.Ui("input_disabled")
        };
        field.gameObject.AddComponent<InputFeel>().Init(field, onSubmit);
        return field;
    }

    // ---------- 滑桿與開關 ----------

    public static Slider Slider(Transform parent, float value, UnityAction<float> onChanged, string name)
    {
        RectTransform rt = Node(parent, name);
        rt.sizeDelta = new Vector2(160f, 20f);
        Slider s = rt.gameObject.AddComponent<Slider>();
        Image track = Img(rt, WhArt.Ui("slider_track"), "Track", true);
        RectTransform tr = (RectTransform)track.transform;
        tr.anchorMin = new Vector2(0f, 0.5f);
        tr.anchorMax = new Vector2(1f, 0.5f);
        tr.pivot = new Vector2(0.5f, 0.5f);
        tr.sizeDelta = new Vector2(0f, 8f);

        RectTransform fillArea = Fill(Node(track.transform, "FillArea"), 2f, 2f, 2f, 2f);
        Image fill = Img(fillArea, WhArt.Ui("slider_fill"), "Fill");
        RectTransform fr = (RectTransform)fill.transform;
        fr.sizeDelta = Vector2.zero;

        RectTransform handleArea = Fill(Node(rt, "HandleArea"), 5f, 0f, 5f, 0f);
        Image handle = Img(handleArea, WhArt.Ui("slider_handle_normal"), "Handle", true);
        RectTransform hr = (RectTransform)handle.transform;
        hr.sizeDelta = new Vector2(WhArt.Ui("slider_handle_normal").rect.width, 0f);

        s.fillRect = fr;
        s.handleRect = hr;
        s.targetGraphic = handle;
        s.transition = Selectable.Transition.SpriteSwap;
        s.spriteState = new SpriteState
        {
            highlightedSprite = WhArt.Ui("slider_handle_hover"),
            pressedSprite = WhArt.Ui("slider_handle_pressed"),
            selectedSprite = WhArt.Ui("slider_handle_hover")
        };
        handle.type = Image.Type.Simple;
        handle.preserveAspect = true;
        s.minValue = 0f;
        s.maxValue = 1f;
        s.value = value;
        s.onValueChanged.AddListener(onChanged);
        return s;
    }

    public static PixelToggle Toggle(Transform parent, bool value, Action<bool> onChanged, string name)
    {
        RectTransform rt = Node(parent, name);
        rt.sizeDelta = new Vector2(34f, 18f);
        PixelToggle t = rt.gameObject.AddComponent<PixelToggle>();
        t.Build(value, onChanged);
        return t;
    }

    // ---------- 捲動區 ----------

    /// <summary>垂直捲動區；內容放進回傳 ScrollRect 的 content。</summary>
    public static ScrollRect Scroll(Transform parent, string name)
    {
        RectTransform rt = Node(parent, name);
        ScrollRect scroll = rt.gameObject.AddComponent<ScrollRect>();
        Image hit = rt.gameObject.AddComponent<Image>();
        hit.color = Color.clear;

        RectTransform view = Fill(Node(rt, "Viewport"), 0f, 0f, 9f, 0f);
        view.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Node(view, "Content");
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;

        Image track = Img(rt, WhArt.Ui("scroll_track"), "Scrollbar", true);
        RectTransform tr = (RectTransform)track.transform;
        tr.anchorMin = new Vector2(1f, 0f);
        tr.anchorMax = new Vector2(1f, 1f);
        tr.pivot = new Vector2(1f, 0.5f);
        tr.sizeDelta = new Vector2(7f, 0f);
        tr.anchoredPosition = Vector2.zero;
        Image handle = Img(track.transform, WhArt.Ui("scroll_handle_normal"), "Handle", true);
        RectTransform hr = (RectTransform)handle.transform;
        hr.sizeDelta = Vector2.zero;
        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = hr;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.transition = Selectable.Transition.SpriteSwap;
        bar.spriteState = new SpriteState { highlightedSprite = WhArt.Ui("scroll_handle_hover"), pressedSprite = WhArt.Ui("scroll_handle_hover") };
        bar.navigation = new Navigation { mode = Navigation.Mode.None };

        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 18f;
        scroll.inertia = false;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        return scroll;
    }

    // ---------- 複合元件 ----------

    /// <summary>緞帶標題（會議、投票、結算）。</summary>
    public static Text Ribbon(Transform parent, string text, float width, out Image ribbon)
    {
        ribbon = Img(parent, WhArt.Ui("ribbon"), "Ribbon");
        ((RectTransform)ribbon.transform).sizeDelta = new Vector2(width, 28f);
        Text t = Label(ribbon.transform, text, UiTheme.Ribbon, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fill(t, 0f, 0f, 0f, 6f);
        return t;
    }

    /// <summary>進度條：回傳可設定 0..1 的控制元件。</summary>
    public static PixelBar Bar(Transform parent, string fill, string name)
    {
        Image frame = Img(parent, WhArt.Ui("bar_frame"), name);
        PixelBar bar = frame.gameObject.AddComponent<PixelBar>();
        bar.Build(fill);
        return bar;
    }

    /// <summary>木框視窗：標題列＋關閉按鈕，內容放進回傳的節點。</summary>
    public static RectTransform Window(Transform parent, string title, string icon, int w, int h, UnityAction onClose, out RectTransform window)
    {
        Image wood = Panel(parent, "panel_wood", "Window_" + title);
        window = At((RectTransform)wood.transform, Anchor.Center, 0f, 0f, w, h);
        window.gameObject.AddComponent<ToastLayer.CenterWindow>();
        Image plate = Img(window, WhArt.Ui("plaque"), "TitlePlate");
        int tw = TextWidth(title) + (icon != null ? 20 : 0) + 32;
        At(plate, Anchor.Top, 0f, 7f, (tw + 1) & ~1, 22f);
        Text t = Label(plate.transform, title, UiTheme.Ribbon, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        Fill(t, icon != null ? 20f : 0f, 0f, 0f, 2f);
        if (icon != null) At(Icon(plate.transform, icon), Anchor.Left, 13f, 1f, 16f, 16f);
        if (onClose != null)
        {
            PixelButton close = IconButton(window, "cross", null, onClose, ButtonStyle.Danger);
            close.name = "Btn_Close";
            At(close, Anchor.TopRight, 5f, 5f, 24f, 24f);
        }
        return Fill(Node(window, "Body"), 16f, 20f, 16f, 16f);
    }

    public static void Clear(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(parent.GetChild(i).gameObject);
    }
}
