using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全遊戲共用提示訊息（跨場景常駐）：畫面上方最多三則，滑入後自動淡出；相同訊息只刷新時間不重複堆疊。
/// 顏色條代表類別（危險／警告／成功／資訊），文字維持高對比易讀。
/// </summary>
public class ToastLayer : MonoBehaviour
{
    private const int MaxToasts = 3;
    private const int MaxWidth = 380;

    private sealed class Toast
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public string Message;
        public float Age;
        public float Life;
        public float Y;
        public bool Low;
    }

    /// <summary>掛在置中視窗上：視窗開著時，提示改放在畫面下緣，不蓋住標題與關閉鈕。</summary>
    public class CenterWindow : MonoBehaviour
    {
        private void OnEnable()
        {
            _windows++;
            if (_instance == null) return;
            foreach (Toast t in _instance._toasts)
            {
                if (!t.Low) t.Age = Mathf.Max(t.Age, t.Life);
            }
        }

        private void OnDisable()
        {
            _windows--;
        }
    }

    private static ToastLayer _instance;
    private static int _windows;

    /// <summary>第一則提示距離畫面上緣的位置（依畫面上方既有介面調整）。</summary>
    public static int TopOffset = 44;

    /// <summary>全螢幕介面（會議桌）可接手顯示提示；回傳 true 代表已自行顯示，不再彈出浮動提示。</summary>
    public static System.Func<string, Color, bool> Redirect;

    private readonly List<Toast> _toasts = new List<Toast>();

    private void Awake()
    {
        _instance = this;
        GameEventBus.OnToastMessage += Show;
    }

    private void OnDestroy()
    {
        GameEventBus.OnToastMessage -= Show;
    }

    private void Show(string message, Color color)
    {
        if (Redirect != null && Redirect(message, color)) return;
        foreach (Toast t in _toasts)
        {
            if (t.Message != message || t.Age > t.Life) continue;
            t.Age = Mathf.Min(t.Age, 0.2f);
            return;
        }
        while (_toasts.Count >= MaxToasts) Remove(0);

        Image box = UiKit.Panel(UiRoot.Layer(UiLayer.Toast), "panel_hud", "Toast", false);
        Text text = UiKit.Label(box.transform, message, UiTheme.PaperBright, TextAnchor.UpperLeft);
        int w = Mathf.Min(MaxWidth, UiKit.TextWidth(message) + 2);
        int h = UiKit.Flow(text, w);
        RectTransform root = UiKit.At((RectTransform)box.transform, Anchor.Top, 0f, -TopOffset, (w + 27) & ~1, (h + 13) & ~1);
        UiKit.Fill(text, 17f, 6f, 8f, 5f);
        Image bar = UiKit.Solid(root, color, "Accent");
        UiKit.At(bar, Anchor.Left, 6f, 0f, 3f, root.sizeDelta.y - 12f);
        CanvasGroup group = UiKit.Group(root);
        group.blocksRaycasts = false;
        group.alpha = 0f;

        Toast toast = new Toast
        {
            Root = root,
            Group = group,
            Message = message,
            Life = Mathf.Max(UiTheme.ToastSeconds, 1.6f + message.Length * 0.11f),
            Low = _windows > 0
        };
        _toasts.Add(toast);
        toast.Y = TargetY(_toasts.Count - 1) + (toast.Low ? -10f : 10f);
        Sfx.Play("ui_toast", 0.55f);
    }

    private float TargetY(int index)
    {
        bool low = _toasts[index].Low;
        float y = low ? 10f - UiRoot.Size.y : -TopOffset;
        for (int i = 0; i < index; i++)
        {
            if (_toasts[i].Low == low) y += (_toasts[i].Root.sizeDelta.y + 4f) * (low ? 1f : -1f);
        }
        return low ? y + _toasts[index].Root.sizeDelta.y : y;
    }

    private void Remove(int index)
    {
        if (_toasts[index].Root != null) Destroy(_toasts[index].Root.gameObject);
        _toasts.RemoveAt(index);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            Toast t = _toasts[i];
            t.Age += dt;
            if (t.Age > t.Life + 0.25f || t.Root == null)
            {
                Remove(i);
                continue;
            }
            t.Group.alpha = t.Age < 0.14f ? t.Age / 0.14f : t.Age > t.Life ? 1f - (t.Age - t.Life) / 0.25f : 1f;
        }
        for (int i = 0; i < _toasts.Count; i++)
        {
            Toast t = _toasts[i];
            t.Y = Mathf.MoveTowards(t.Y, TargetY(i), dt * 140f);
            t.Root.anchoredPosition = new Vector2(0f, Mathf.Round(t.Y));
        }
    }

    /// <summary>切換主要畫面時清空殘留提示。</summary>
    public static void Clear()
    {
        if (UiRoot.Instance == null) return;
        ToastLayer layer = UiRoot.Instance.GetComponent<ToastLayer>();
        while (layer != null && layer._toasts.Count > 0) layer.Remove(0);
    }
}
