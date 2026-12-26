using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 面板開關的共用動態：約 160 ms 的滑入＋淡入，位移以整數像素進行。
/// 開啟瞬間即可操作（不鎖輸入），關閉時立即停止接收點擊。
/// </summary>
public class PanelMotion : MonoBehaviour
{
    private RectTransform _rt;
    private CanvasGroup _group;
    private Vector2 _home;
    private Coroutine _routine;
    private bool _ready;

    public bool Closing { get; private set; }

    private static PanelMotion Of(RectTransform panel)
    {
        PanelMotion m = panel.GetComponent<PanelMotion>();
        if (m == null) m = panel.gameObject.AddComponent<PanelMotion>();
        if (!m._ready)
        {
            m._rt = panel;
            m._group = UiKit.Group(panel);
            m._home = panel.anchoredPosition;
            m._ready = true;
        }
        return m;
    }

    /// <summary>重新設定停駐位置（版面因視窗大小改變而移動時呼叫）。</summary>
    public static void SetHome(RectTransform panel, Vector2 home)
    {
        PanelMotion m = Of(panel);
        m._home = home;
        if (m._routine == null) panel.anchoredPosition = home;
    }

    public static void Open(RectTransform panel, float slideX = 0f, float slideY = -10f, float seconds = UiTheme.Panel, Action done = null)
    {
        panel.gameObject.SetActive(true);
        PanelMotion m = Of(panel);
        m.Closing = false;
        m._group.blocksRaycasts = true;
        m._group.interactable = true;
        m.Play(new Vector2(slideX, slideY), true, seconds, done);
    }

    /// <summary>關閉；destroy = true 時播放完畢後銷毀，否則停用物件。</summary>
    public static void Close(RectTransform panel, bool destroy = false, float slideX = 0f, float slideY = -8f, float seconds = 0.12f, Action done = null)
    {
        if (panel == null) return;
        if (!panel.gameObject.activeInHierarchy)
        {
            if (destroy) Destroy(panel.gameObject);
            else panel.gameObject.SetActive(false);
            if (done != null) done();
            return;
        }
        PanelMotion m = Of(panel);
        if (m.Closing) return;
        m.Closing = true;
        m._group.blocksRaycasts = false;
        m._group.interactable = false;
        m.Play(new Vector2(slideX, slideY), false, seconds, () =>
        {
            m.Closing = false;
            if (destroy) Destroy(panel.gameObject);
            else panel.gameObject.SetActive(false);
            if (done != null) done();
        });
    }

    private void Play(Vector2 offset, bool opening, float seconds, Action done)
    {
        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(Run(offset, opening, seconds, done));
    }

    private IEnumerator Run(Vector2 offset, bool opening, float seconds, Action done)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            float k = opening ? UiTheme.EaseOut(t / seconds) : 1f - UiTheme.EaseIn(t / seconds);
            Apply(offset, k);
            yield return null;
        }
        Apply(offset, opening ? 1f : 0f);
        _routine = null;
        if (done != null) done();
    }

    private void Apply(Vector2 offset, float k)
    {
        _group.alpha = Mathf.Clamp01(k);
        Vector2 o = offset * (1f - k);
        _rt.anchoredPosition = _home + new Vector2(Mathf.Round(o.x), Mathf.Round(o.y));
    }

    private void OnDisable()
    {
        _routine = null;
        if (!_ready) return;
        _rt.anchoredPosition = _home;
        _group.alpha = 1f;
    }
}
