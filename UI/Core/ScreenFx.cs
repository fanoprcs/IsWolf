using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>轉場樣式：抖動溶解（一般換頁）、圓形收束（死亡、結局）、風雪橫掃（進出山莊）。</summary>
public enum Wipe
{
    Dissolve = 0,
    Iris = 1,
    Snow = 2
}

/// <summary>
/// 全螢幕轉場與閃光（跨場景常駐）。遊戲啟動時即為遮蔽狀態，第一個畫面準備好後才揭開，
/// 因此任何時刻都不會看到未完成的畫面。
/// </summary>
public class ScreenFx : MonoBehaviour
{
    private static readonly int CoverId = Shader.PropertyToID("_Cover");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int ResId = Shader.PropertyToID("_Res");
    private static readonly int CenterId = Shader.PropertyToID("_Center");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static ScreenFx _i;

    private Image _cover;
    private Image _flash;
    private Material _mat;
    private float _value = 1f;
    private Coroutine _run;
    private Action _done;
    private bool _playing;
    private Coroutine _flashRun;

    public static bool Covered { get { return _i != null && _i._value > 0.99f; } }

    private void Awake()
    {
        _i = this;
        Transform top = UiKit.Fill(UiKit.Node(UiRoot.CanvasOf(UiLayer.Cover).transform, "Transition"));
        _mat = new Material(WhArt.LoadShader("WhTransition"));
        _mat.SetColor(ColorId, UiTheme.Ink);
        _cover = UiKit.Fill(UiKit.Solid(top, Color.white, "Wipe", true));
        _cover.material = _mat;
        _flash = UiKit.Fill(UiKit.Solid(top, Color.clear, "Flash"));
        _flash.enabled = false;
        Apply();
    }

    private void Apply()
    {
        _mat.SetFloat(CoverId, _value);
        _mat.SetVector(ResId, new Vector4((float)Screen.width / UiRoot.Scale, (float)Screen.height / UiRoot.Scale, 0f, 0f));
        _cover.enabled = _value > 0.001f;
    }

    public static void Cover(Wipe wipe = Wipe.Dissolve, float seconds = UiTheme.Screen, Action done = null)
    {
        _i.Play(wipe, 1f, seconds, done);
    }

    public static void Reveal(Wipe wipe = Wipe.Dissolve, float seconds = UiTheme.Screen, Action done = null)
    {
        _i.Play(wipe, 0f, seconds, done);
    }

    /// <summary>
    /// 等到沒有轉場在進行（用法：yield return ScreenFx.Settle()）。
    /// 不要直接等待轉場的協程：它一旦被另一個轉場取代，等待的人永遠不會醒來。
    /// </summary>
    public static IEnumerator Settle()
    {
        while (_i._playing) yield return null;
    }

    /// <summary>圓形收束的中心（0..1 視窗座標）。</summary>
    public static void SetCenter(Vector2 viewport)
    {
        _i._mat.SetVector(CenterId, viewport);
    }

    private void Play(Wipe wipe, float target, float seconds, Action done)
    {
        Action interrupted = _done;
        _done = done;
        if (_run != null) StopCoroutine(_run);
        _playing = true;
        _run = StartCoroutine(Run(wipe, target, seconds));
        // 被取代的轉場，後續動作（載入場景、揭曉身分）仍然要執行，否則流程會停在原地
        if (interrupted != null) interrupted();
    }

    private IEnumerator Run(Wipe wipe, float target, float seconds)
    {
        _mat.SetFloat(ModeId, (float)wipe);
        float from = _value;
        for (float t = 0f; t < seconds; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            _value = Mathf.Lerp(from, target, UiTheme.EaseInOut(t / seconds));
            Apply();
            yield return null;
        }
        _value = target;
        Apply();
        _playing = false;
        Action done = _done;
        _done = null;
        if (done != null) done();
    }

    /// <summary>短暫全螢幕閃色（投票定案、死亡）。</summary>
    public static void Flash(Color color, float seconds)
    {
        if (!Settings.FlashEnabled) return;
        if (_i._flashRun != null) _i.StopCoroutine(_i._flashRun);
        _i._flashRun = _i.StartCoroutine(_i.FlashRoutine(color, seconds));
    }

    private IEnumerator FlashRoutine(Color color, float seconds)
    {
        _flash.enabled = true;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            _flash.color = UiTheme.WithAlpha(color, color.a * (1f - t / seconds));
            yield return null;
        }
        _flash.enabled = false;
        _flashRun = null;
    }
}
