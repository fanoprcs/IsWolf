using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 全遊戲共用按鈕：
/// - Normal／Hover／Pressed／Disabled／Selected 各有獨立的手繪材質；按下時面板下沉 2 px、文字同步位移。
/// - Focused 由 FocusFrame 以四角金框顯示（僅鍵盤操作時出現，滑鼠操作不干擾畫面）。
/// - 點擊會有短暫亮起與音效；滑鼠點擊後自動取消選取，避免空白鍵誤觸。
/// </summary>
public class PixelButton : Button
{
    public string ClickSound = "ui_click";
    public string HoverSound = "ui_hover";

    public Text LabelText { get; private set; }
    public Image IconImage { get; private set; }
    public RectTransform Content { get; private set; }

    private Image _face;
    private Image _flash;
    private string _prefix;
    private bool _tile;
    private bool _hover;
    private bool _picked;
    private Color _ink = Color.white;
    private Color _inkOff = UiTheme.Disabled;
    private SelectionState _state;
    private Coroutine _flashRoutine;

    /// <summary>已選取（分頁、目前選項、投票對象），與鍵盤聚焦無關。</summary>
    public bool Picked
    {
        get { return _picked; }
        set
        {
            if (_picked == value) return;
            _picked = value;
            Repaint();
        }
    }

    public string Label
    {
        get { return LabelText != null ? LabelText.text : string.Empty; }
        set
        {
            if (LabelText == null || LabelText.text == value) return;
            LabelText.text = value;
            Arrange();
        }
    }

    public void Build(ButtonStyle style, string label, string icon)
    {
        SetupFace(UiTheme.ButtonSprite(style), false);
        _ink = UiTheme.ButtonText(style);
        _inkOff = UiTheme.DisabledText(style);
        if (!string.IsNullOrEmpty(icon)) IconImage = UiKit.Icon(Content, icon);
        if (!string.IsNullOrEmpty(label))
        {
            LabelText = UiKit.Label(Content, label, _ink, TextAnchor.MiddleCenter);
            LabelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }
        ((RectTransform)transform).sizeDelta = new Vector2(IdealWidth, UiTheme.ButtonHeight);
        Arrange();
        Repaint();
    }

    public void BuildTile(string spritePrefix)
    {
        SetupFace(spritePrefix, true);
        Repaint();
    }

    /// <summary>更換材質層級（例如「準備」切換為「取消準備」）。</summary>
    public void SetStyle(ButtonStyle style)
    {
        _prefix = UiTheme.ButtonSprite(style);
        _ink = UiTheme.ButtonText(style);
        _inkOff = UiTheme.DisabledText(style);
        Repaint();
    }

    /// <summary>更換圖塊素材前綴（例如玩家卡轉為死亡外觀）。</summary>
    public void SetSkin(string spritePrefix)
    {
        if (_prefix == spritePrefix) return;
        _prefix = spritePrefix;
        Repaint();
    }

    public void SetIcon(string icon)
    {
        if (IconImage != null) UiKit.SetSprite(IconImage, WhArt.Icon(icon));
    }

    public int IdealWidth
    {
        get
        {
            int w = 22;
            if (IconImage != null) w += UiTheme.IconSize;
            if (LabelText != null) w += UiKit.TextWidth(LabelText.text);
            if (IconImage != null && LabelText != null) w += 5;
            return (w + 1) & ~1;
        }
    }

    private void SetupFace(string prefix, bool tile)
    {
        _prefix = prefix;
        _tile = tile;
        _face = gameObject.AddComponent<Image>();
        targetGraphic = _face;
        transition = Transition.None;
        Content = UiKit.Fill(UiKit.Node(transform, "Content"));
        _flash = UiKit.Fill(UiKit.Solid(transform, Color.clear, "Flash"), 2f, 2f, 2f, tile ? 2f : 4f);
        _flash.enabled = false;
    }

    private void Arrange()
    {
        if (IconImage == null && LabelText == null) return;
        int text = LabelText != null ? UiKit.TextWidth(LabelText.text) : 0;
        int icon = IconImage != null ? UiTheme.IconSize : 0;
        int gap = text > 0 && icon > 0 ? 5 : 0;
        int left = -(text + icon + gap) / 2;
        if (IconImage != null) UiKit.At(IconImage, Anchor.Center, left + icon / 2, 1f, icon, icon);
        if (LabelText != null) UiKit.At(LabelText, Anchor.Center, left + icon + gap + text / 2, 1f, text + 2, 16f);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _hover = false;
        Repaint();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (_hover) UiRoot.SetHandCursor(false);
        _hover = false;
        if (_flash != null) _flash.enabled = false;
        _flashRoutine = null;
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        _state = state;
        Repaint();
    }

    private void Repaint()
    {
        if (_face == null) return;
        bool disabled = _state == SelectionState.Disabled || !IsInteractable();
        bool pressed = !disabled && _state == SelectionState.Pressed;
        string face = pressed ? "pressed" : _picked ? "selected" : disabled ? "disabled" : _hover ? "hover" : "normal";
        string full = _prefix + face;
        bool plain = !WhArt.Has("ui", full);
        // 圖塊素材不一定具備全部狀態：依序退回 hover → normal → 單一底圖，並以亮度補足回饋
        if (plain) full = _prefix + (pressed && WhArt.Has("ui", _prefix + "hover") ? "hover" : "normal");
        if (plain && !WhArt.Has("ui", full)) full = _prefix.TrimEnd('_');
        UiKit.SetSprite(_face, WhArt.Ui(full));
        if (_flash != null && _flashRoutine == null)
        {
            _flash.enabled = plain && _hover && !disabled;
            _flash.color = new Color(1f, 0.96f, 0.82f, 0.12f);
        }
        bool noDisabledArt = disabled && !WhArt.Has("ui", _prefix + "disabled");
        _face.color = noDisabledArt ? new Color(0.62f, 0.6f, 0.68f, 1f) : Color.white;

        if (Content != null)
        {
            float dy = pressed || (_picked && !_tile) ? -2f : _hover && !disabled ? 1f : 0f;
            if (_tile) dy = pressed ? -1f : 0f;
            Content.anchoredPosition = new Vector2(0f, dy);
        }
        if (LabelText != null) LabelText.color = disabled && !_picked ? _inkOff : _ink;
        if (IconImage != null) IconImage.color = disabled && !_picked ? new Color(1f, 1f, 1f, 0.42f) : Color.white;
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        _hover = true;
        Repaint();
        if (!IsInteractable()) return;
        UiRoot.SetHandCursor(true);
        if (!string.IsNullOrEmpty(HoverSound)) Sfx.Play(HoverSound, 0.45f);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        _hover = false;
        UiRoot.SetHandCursor(false);
        Repaint();
    }

    public override void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (IsActive() && IsInteractable()) Feedback();
        UiRoot.ClearSelection();
        base.OnPointerClick(eventData);
    }

    public override void OnSubmit(BaseEventData eventData)
    {
        if (IsActive() && IsInteractable()) Feedback();
        base.OnSubmit(eventData);
    }

    private void Feedback()
    {
        if (!string.IsNullOrEmpty(ClickSound)) Sfx.Play(ClickSound, 0.8f);
        if (_flash == null || !isActiveAndEnabled) return;
        if (_flashRoutine != null) StopCoroutine(_flashRoutine);
        _flashRoutine = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        _flash.enabled = true;
        const float length = 0.14f;
        for (float t = 0f; t < length; t += Time.unscaledDeltaTime)
        {
            _flash.color = new Color(1f, 0.96f, 0.82f, 0.42f * (1f - t / length));
            yield return null;
        }
        _flash.enabled = false;
        _flashRoutine = null;
        Repaint();
    }
}
