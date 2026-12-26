using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 本地玩家陣亡：血色閃光 → 角色倒下 → 靈魂升起，並說明幽靈可以做什麼。
/// 只說明死因，不透露兇手身分；可點擊略過。
/// </summary>
public class DeathView : MonoBehaviour
{
    private RectTransform _root;
    private CanvasGroup _group;
    private float _openedAt;
    private bool _skip;

    public static void Open(RectTransform root, DeathCause cause, int skin)
    {
        DeathView v = root.gameObject.AddComponent<DeathView>();
        v._root = root;
        v.Build(cause, skin);
    }

    private static string Title(DeathCause cause)
    {
        switch (cause)
        {
            case DeathCause.WolfKill: return "你遭到狼人獵殺";
            case DeathCause.HunterShot: return "你被銀彈擊中";
            case DeathCause.ExileFreeze: return "你在風雪中凍死";
            default: return "你已經死亡";
        }
    }

    private void Build(DeathCause cause, int skin)
    {
        bool frozen = cause == DeathCause.ExileFreeze;
        Color accent = frozen ? UiTheme.Ice : UiTheme.Danger;
        _group = UiKit.Group(_root);
        UiKit.Fill(UiKit.Solid(_root, UiTheme.WithAlpha(UiTheme.Ink, 0.62f), "Dim", true), -4f, -4f, -4f, -4f);
        Image vignette = UiKit.Img(_root, WhArt.Ui("vignette"), "Mood");
        UiKit.Fill(vignette, -4f, -4f, -4f, -4f);
        vignette.color = UiTheme.WithAlpha(frozen ? UiTheme.Hex("4c689f") : UiTheme.Hex("9a2030"), 0.75f);

        float w = Mathf.Min(UiRoot.Size.x + 60f, 640f);
        Image band = UiKit.Img(_root, WhArt.Ui("band"), "Band");
        UiKit.At(band, Anchor.Center, 0f, 0f, w, 132f);
        UiCharacter corpse = UiCharacter.Create(band.transform, skin, "Corpse");
        Place(corpse, 0f, 4f);
        UiCharacter spirit = UiCharacter.Create(band.transform, skin, "Spirit");
        Place(spirit, 0f, 4f);
        spirit.SetShadow(false);
        spirit.Play("ghost_down");
        spirit.Tint = Color.clear;
        if (frozen) corpse.Play("frozen_down");
        else corpse.PlayOnce("hit_down", "idle_down", () => corpse.PlayOnce("death_down", "corpse_down"));

        Text title = UiKit.Outlined(UiKit.Label(band.transform, Title(cause), accent, TextAnchor.MiddleCenter, UiTheme.Title, "Title"));
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(title, Anchor.Center, 0f, -18f, 400f, 30f);
        Text hint = UiKit.Outlined(UiKit.Label(band.transform, "你成為了幽靈：可以穿牆、旁觀所有人，並與其他亡者交談。", UiTheme.Paper, TextAnchor.MiddleCenter));
        UiKit.At(hint, Anchor.Center, 0f, -42f, w - 40f, 16f);
        _openedAt = Time.unscaledTime;
        EscapeStack.Push(OnEscape);
        StartCoroutine(Run((RectTransform)band.transform, corpse, spirit, accent));
    }

    private static void Place(UiCharacter c, float x, float y)
    {
        RectTransform rt = (RectTransform)c.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
    }

    private IEnumerator Run(RectTransform band, UiCharacter corpse, UiCharacter spirit, Color accent)
    {
        ScreenFx.Flash(UiTheme.WithAlpha(accent, 0.7f), 0.4f);
        Sfx.Play("death", 0.9f);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.Duck(0.25f, 0.4f);
        RectTransform ghost = (RectTransform)spirit.transform;
        const float open = 0.18f, rise = 1.25f, length = 4.0f;
        bool sang = false;
        for (float t = 0f; t < length && !_skip; t += Time.unscaledDeltaTime)
        {
            float k = UiTheme.EaseOut(Mathf.Clamp01(t / open));
            _group.alpha = k;
            band.sizeDelta = new Vector2(band.sizeDelta.x, Mathf.Max(12f, Mathf.Round(66f * k) * 2f));
            if (t > rise)
            {
                if (!sang)
                {
                    sang = true;
                    Sfx.Play("ghost", 0.8f);
                }
                float r = Mathf.Clamp01((t - rise) / 1.1f);
                ghost.anchoredPosition = new Vector2(0f, Mathf.Round(4f + 16f * UiTheme.EaseOut(r)));
                spirit.Tint = new Color(0.78f, 0.92f, 1f, Mathf.Round(r * 6f) / 6f * 0.85f);
                corpse.Tint = Color.Lerp(Color.white, new Color(0.62f, 0.58f, 0.68f, 1f), r);
            }
            yield return null;
        }
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.Duck(1f, 1.2f);
        for (float t = 0f; t < 0.24f; t += Time.unscaledDeltaTime)
        {
            _group.alpha = 1f - t / 0.24f;
            yield return null;
        }
        Destroy(_root.gameObject);
    }

    private void Update()
    {
        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space)) Skip();
    }

    private void Skip()
    {
        if (Time.unscaledTime - _openedAt > 0.8f) _skip = true;
    }

    private void OnEscape()
    {
        EscapeStack.Push(OnEscape);
        Skip();
    }

    private void OnDestroy()
    {
        EscapeStack.Remove(OnEscape);
    }
}
