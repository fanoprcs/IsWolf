using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>像素開關。</summary>
public class PixelToggle : Selectable, IPointerClickHandler, ISubmitHandler
{
    private Image _img;
    private bool _hover;
    private bool _value;
    private Action<bool> _changed;

    public bool Value
    {
        get { return _value; }
        set
        {
            _value = value;
            Repaint();
        }
    }

    public void Build(bool value, Action<bool> changed)
    {
        _img = gameObject.AddComponent<Image>();
        targetGraphic = _img;
        transition = Transition.None;
        _changed = changed;
        Value = value;
    }

    private void Repaint()
    {
        if (_img == null) return;
        _img.sprite = WhArt.Ui((_value ? "toggle_on" : "toggle_off") + (_hover && IsInteractable() ? "_hover" : string.Empty));
        _img.color = IsInteractable() ? Color.white : new Color(1f, 1f, 1f, 0.5f);
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        Repaint();
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        _hover = true;
        if (IsInteractable()) UiRoot.SetHandCursor(true);
        Repaint();
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        _hover = false;
        UiRoot.SetHandCursor(false);
        Repaint();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Flip();
        UiRoot.ClearSelection();
    }

    public void OnSubmit(BaseEventData eventData)
    {
        Flip();
    }

    private void Flip()
    {
        if (!IsActive() || !IsInteractable()) return;
        Value = !_value;
        Sfx.Play("ui_toggle", 0.8f);
        if (_changed != null) _changed(_value);
    }
}

/// <summary>像素進度條：填色寬度永遠取整數像素。</summary>
public class PixelBar : MonoBehaviour
{
    private RectTransform _fill;
    private Image _img;
    private float _value;

    public float Value
    {
        get { return _value; }
        set
        {
            _value = Mathf.Clamp01(value);
            Resize();
        }
    }

    public void Build(string fill)
    {
        RectTransform area = UiKit.Fill(UiKit.Node(transform, "Area"), 4f, 4f, 4f, 4f);
        _img = UiKit.Img(area, WhArt.Ui(fill), "Fill");
        _fill = (RectTransform)_img.transform;
        _fill.anchorMin = new Vector2(0f, 0f);
        _fill.anchorMax = new Vector2(0f, 1f);
        _fill.pivot = new Vector2(0f, 0.5f);
        _fill.anchoredPosition = Vector2.zero;
        Value = 0f;
    }

    public void SetFill(string fill)
    {
        UiKit.SetSprite(_img, WhArt.Ui(fill));
        Resize();
    }

    private void Resize()
    {
        if (_fill == null) return;
        float w = ((RectTransform)_fill.parent).rect.width;
        float px = Mathf.Round(w * _value);
        _fill.sizeDelta = new Vector2(px, 0f);
        _img.enabled = px >= 1f;
    }

    private void OnRectTransformDimensionsChange()
    {
        Resize();
    }
}

/// <summary>輸入框手感：聚焦、錯誤狀態、打字音效與 Enter 送出。</summary>
public class InputFeel : MonoBehaviour
{
    private InputField _field;
    private Image _img;
    private bool _error;
    private float _lastType;

    public void Init(InputField field, UnityAction<string> onSubmit)
    {
        _field = field;
        _img = field.GetComponent<Image>();
        field.onValueChanged.AddListener(OnTyped);
        if (onSubmit != null) field.onSubmit.AddListener(onSubmit);
    }

    /// <summary>驗證失敗時以紅框標示；重新輸入後自動解除。</summary>
    public void SetError(bool error)
    {
        if (_error == error) return;
        _error = error;
        UiKit.SetSprite(_img, WhArt.Ui(error ? "input_error" : "input_normal"));
        _field.transition = error ? Selectable.Transition.None : Selectable.Transition.SpriteSwap;
        _img.overrideSprite = null;
    }

    private void OnTyped(string value)
    {
        SetError(false);
        if (!_field.isFocused || Time.unscaledTime - _lastType < 0.03f) return;
        _lastType = Time.unscaledTime;
        Sfx.Play("ui_type", 0.4f, UnityEngine.Random.Range(0.94f, 1.08f));
    }

    /// <summary>送出後保留焦點，方便連續輸入。</summary>
    public static void Refocus(InputField field)
    {
        field.text = string.Empty;
        field.ActivateInputField();
    }
}

/// <summary>鍵盤聚焦框：四角金框跟隨目前選取的控制項，只在使用鍵盤導覽時顯示。</summary>
public class FocusFrame : MonoBehaviour
{
    private Image _frame;

    private void Start()
    {
        _frame = UiKit.Img(UiRoot.Layer(UiLayer.Tooltip), WhArt.Ui("focus"), "FocusFrame");
        _frame.enabled = false;
    }

    private void LateUpdate()
    {
        GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        bool show = UiRoot.KeyboardMode && sel != null && sel.activeInHierarchy && sel.GetComponent<InputField>() == null;
        _frame.enabled = show;
        if (!show) return;
        Rect r = UiRoot.LogicalRect((RectTransform)sel.transform);
        float grow = Mathf.Floor(Mathf.PingPong(Time.unscaledTime * 3f, 1.99f)) + 3f;
        UiKit.At(_frame, Anchor.BottomLeft, r.xMin - grow, r.yMin - grow, r.width + grow * 2f, r.height + grow * 2f);
    }
}
