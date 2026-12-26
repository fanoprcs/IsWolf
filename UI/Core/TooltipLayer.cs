using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>滑鼠停留時顯示說明。</summary>
public class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public string Text;

    public void OnPointerEnter(PointerEventData eventData) { TooltipLayer.Request(this); }
    public void OnPointerExit(PointerEventData eventData) { TooltipLayer.Release(this); }
    private void OnDisable() { TooltipLayer.Release(this); }
}

/// <summary>全遊戲共用 Tooltip：停留 0.35 秒出現，自動避開畫面邊緣。</summary>
public class TooltipLayer : MonoBehaviour
{
    private const float Delay = 0.35f;
    private const int MaxWidth = 220;

    private static TooltipLayer _instance;

    private RectTransform _box;
    private Image _arrow;
    private Text _text;
    private CanvasGroup _group;
    private TooltipTrigger _owner;
    private float _since;
    private bool _shown;

    private void Start()
    {
        _instance = this;
        Image panel = UiKit.Panel(UiRoot.Layer(UiLayer.Tooltip), "tooltip", "Tooltip", false);
        _box = (RectTransform)panel.transform;
        _group = UiKit.Group(panel);
        _group.blocksRaycasts = false;
        _arrow = UiKit.Img(_box, WhArt.Ui("tooltip_arrow"), "Arrow");
        _text = UiKit.Label(_box, string.Empty, UiTheme.PaperBright);
        UiKit.Fill(_text, 9f, 6f, 9f, 6f);
        _box.gameObject.SetActive(false);
    }

    public static void Request(TooltipTrigger owner)
    {
        if (_instance == null || string.IsNullOrEmpty(owner.Text)) return;
        _instance._owner = owner;
        _instance._since = Time.unscaledTime;
    }

    public static void Release(TooltipTrigger owner)
    {
        if (_instance == null || _instance._owner != owner) return;
        _instance._owner = null;
        _instance._shown = false;
        if (_instance._box != null) _instance._box.gameObject.SetActive(false);
    }

    public static void HideAll()
    {
        if (_instance != null && _instance._owner != null) Release(_instance._owner);
    }

    private void LateUpdate()
    {
        if (_owner == null) return;
        if (!_shown)
        {
            if (Time.unscaledTime - _since < Delay) return;
            _shown = true;
            int w = 0;
            foreach (string line in _owner.Text.Split('\n')) w = Mathf.Max(w, UiKit.TextWidth(line));
            w = Mathf.Min(MaxWidth, w + 1);
            int h = UiKit.Flow(_text, _owner.Text, w);
            _box.gameObject.SetActive(true);
            _box.sizeDelta = new Vector2((w + 19) & ~1, (h + 13) & ~1);
        }

        Rect r = UiRoot.LogicalRect((RectTransform)_owner.transform);
        Vector2 size = _box.sizeDelta;
        bool above = r.yMax + size.y + 10f < UiRoot.Size.y;
        float x = Mathf.Clamp(r.center.x - size.x * 0.5f, 4f, UiRoot.Size.x - size.x - 4f);
        float y = above ? r.yMax + 6f : r.yMin - 6f - size.y;
        UiKit.At(_box, Anchor.BottomLeft, x, y, size.x, size.y);
        float ax = Mathf.Clamp(Mathf.Round(r.center.x - x), 10f, size.x - 10f);
        RectTransform at = (RectTransform)_arrow.transform;
        at.anchorMin = at.anchorMax = new Vector2(0f, above ? 0f : 1f);
        at.pivot = new Vector2(0.5f, 1f);
        at.localScale = new Vector3(1f, above ? 1f : -1f, 1f);
        at.anchoredPosition = new Vector2(ax, above ? 2f : -2f);
        _group.alpha = Mathf.Clamp01((Time.unscaledTime - _since - Delay) / UiTheme.Quick);
    }
}
