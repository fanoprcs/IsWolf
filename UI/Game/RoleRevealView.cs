using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 身分揭曉：鼓聲中蓋著的身分牌滑入 → 翻牌 → 顯示職業、陣營、能力說明；狼人會當場現出原形。
/// 第一次點擊會直接翻牌，再次點擊關閉；不操作時會自動收起，不耽誤夜晚的時間。
/// </summary>
public class RoleRevealView : MonoBehaviour
{
    private const int CardW = 112;
    private const int CardH = 160;
    private const float AutoClose = 6f;

    private PlayerSlotData _me;
    private Action _done;
    private RectTransform _root;
    private CanvasGroup _group;
    private RectTransform _card;
    private Image _face;
    private RectTransform _front;
    private RectTransform _info;
    private CanvasGroup _infoGroup;
    private Image _halo;
    private Text _hint;
    private UiCharacter _figure;
    private bool _replay;
    private bool _flipped;
    private bool _skip;
    private float _openedAt;

    /// <param name="replay">對局中從身分卡再次查看：不播鼓聲，直接顯示正面。</param>
    public static RoleRevealView Open(RectTransform root, PlayerSlotData me, bool replay, Action done)
    {
        RoleRevealView v = root.gameObject.AddComponent<RoleRevealView>();
        v._root = root;
        v._me = me;
        v._replay = replay;
        v._done = done;
        v.Build();
        return v;
    }

    private void Build()
    {
        bool wolf = _me.IsWolf;
        _group = UiKit.Group(_root);
        UiKit.Fill(UiKit.Solid(_root, UiTheme.WithAlpha(UiTheme.Ink, 0.88f), "Dim", true), -4f, -4f, -4f, -4f);
        Image vignette = UiKit.Img(_root, WhArt.Ui("vignette"), "Mood");
        UiKit.Fill(vignette, -4f, -4f, -4f, -4f);
        vignette.color = UiTheme.WithAlpha(wolf ? UiTheme.Hex("7a1a28") : UiTheme.Hex("3a5280"), 0.42f);

        int infoW = Mathf.Min(268, UiRoot.Size.x - CardW - 70);
        float left = -Mathf.Round((CardW + 24 + infoW) * 0.5f);
        RectTransform stage = UiKit.At(UiKit.Node(_root, "Stage"), Anchor.Center, 0f, 6f, 0f, 0f);
        _halo = UiKit.Img(stage, WhArt.Get("lights", "radial"), "Halo");
        UiKit.At(_halo, Anchor.Center, left + CardW * 0.5f, 0f, 320f, 320f);
        _halo.color = Color.clear;

        _card = UiKit.At(UiKit.Node(stage, "Card"), Anchor.Center, left + CardW * 0.5f, 0f, CardW, CardH);
        _face = UiKit.Fill(UiKit.Img(_card, WhArt.Get("rolecards", "role_back"), "Face"));
        _front = UiKit.Fill(UiKit.Node(_card, "Front"));
        _figure = UiCharacter.Create(_front, _me.SkinId);
        ((RectTransform)_figure.transform).anchorMin = ((RectTransform)_figure.transform).anchorMax = new Vector2(0.5f, 1f);
        ((RectTransform)_figure.transform).anchoredPosition = new Vector2(0f, -105f);
        Color plate = wolf ? UiTheme.PaperBright : UiTheme.InkTitle;
        Color plateSoft = wolf ? UiTheme.Hex("ffb08a") : UiTheme.InkSoft;
        UiKit.At(UiKit.Label(_front, UiKit.Ellipsis(UiKit.Plain(_me.NickName), 88), plate, TextAnchor.MiddleCenter), Anchor.Top, 0f, -114f, 92f, 16f);
        UiKit.At(UiKit.Label(_front, _me.RoomNumberDisplay + " 號客房", plateSoft, TextAnchor.MiddleCenter), Anchor.Top, 0f, -133f, 92f, 16f);
        _front.gameObject.SetActive(false);

        BuildInfo(stage, left + CardW + 24f, infoW, wolf);

        _hint = UiKit.Outlined(UiKit.Label(_root, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleCenter));
        UiKit.At(_hint, Anchor.Bottom, 0f, 18f, 300f, 16f);
        _openedAt = Time.unscaledTime;
        EscapeStack.Push(OnEscape);
        StartCoroutine(Run());
    }

    private void BuildInfo(RectTransform stage, float x, int w, bool wolf)
    {
        bool leader = _me.IsWolfLeader;
        string role = wolf ? (leader ? "狼人領袖" : "熱沃當狼人") : GameConfig.GetCareerDisplayName(_me.Career);
        if (_me.Career == Careers.engineer) role = "工程師";
        string text = GameConfig.GetCareerDescription(_me.Career, leader);
        int cut = text.IndexOf('】');
        if (cut >= 0) text = text.Substring(cut + 1);

        int pack = 0;
        if (wolf && GameManager.Instance != null)
        {
            foreach (PlayerSlotData p in GameManager.Instance.GetAllPlayers())
            {
                if (p.IsWolf) pack++;
            }
        }

        _info = UiKit.Node(stage, "Info");
        _infoGroup = UiKit.Group(_info);
        UiKit.At(UiKit.Img(_info, WhArt.RoleEmblem(_me.Career, leader), "Emblem"), Anchor.TopLeft, 0f, 0f, 48f, 48f);
        Text title = UiKit.Outlined(UiKit.Label(_info, role, wolf ? UiTheme.Wolf : UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Title, "Role"));
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(title, Anchor.TopLeft, 56f, -2f, w - 56, 28f);
        UiKit.At(UiKit.Label(_info, wolf ? "狼人陣營・夜晚獵殺旅人" : "旅人陣營・找出所有狼人", wolf ? UiTheme.Hex("ffb08a") : UiTheme.Traveler, TextAnchor.MiddleLeft),
            Anchor.TopLeft, 56f, -31f, w - 56, 16f);
        UiKit.TopBar(UiKit.Img(_info, WhArt.Ui("divider"), "Divider"), 0f, 0f, -54f, 7f);
        Text body = UiKit.Label(_info, text, UiTheme.Paper);
        int h = UiKit.Flow(body, w);
        UiKit.At(body, Anchor.TopLeft, 0f, -68f, w, h);
        int y = 68 + h + 8;
        if (wolf)
        {
            // 不公布同伴是誰：要在夜晚的狼群頻道互相出聲才會認得
            Text note = UiKit.Label(_info, pack > 1 ? "狼群共 " + pack + " 名，夜裡在狼群頻道出聲即可相認。" : "這一局只有你一名狼人。", UiTheme.PaperDim);
            int nh = UiKit.Flow(note, w);
            UiKit.At(note, Anchor.TopLeft, 0f, -y, w, nh);
            y += nh;
        }
        UiKit.At(_info, Anchor.TopLeft, 0f, 0f, w, y);
        _info.anchorMin = _info.anchorMax = new Vector2(0.5f, 0.5f);
        _info.anchoredPosition = new Vector2(x, Mathf.Round(y * 0.5f));
        _infoGroup.alpha = 0f;
    }

    private IEnumerator Run()
    {
        PlayerController body = GameManager.Instance != null ? GameManager.Instance.GetLocalPlayerController() : null;
        if (body != null) body.AddMovementLock("reveal");
        Vector2 home = _card.anchoredPosition;
        if (!_replay)
        {
            Sfx.Play("reveal_drum", 0.9f);
            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                float k = UiTheme.EaseOut(t / 0.3f);
                _group.alpha = k;
                _card.anchoredPosition = home + new Vector2(0f, Mathf.Round(-60f * (1f - k)));
                yield return null;
            }
            _group.alpha = 1f;
            _card.anchoredPosition = home;
            _hint.text = "點擊翻開身分牌";
            // 鼓聲漸強時牌面輕微顫動
            for (float t = 0f; t < 1.15f && !_skip; t += Time.unscaledDeltaTime)
            {
                float shake = t > 0.55f ? Mathf.Round(Mathf.Sin(t * 70f) * Mathf.Lerp(0f, 1.6f, (t - 0.55f) / 0.6f)) : 0f;
                _card.anchoredPosition = home + new Vector2(shake, 0f);
                yield return null;
            }
            _card.anchoredPosition = home;
            yield return Flip();
        }
        else
        {
            ShowFront();
            if (_me.IsWolf) _figure.SetWolfForm(true, "wolf_idle_down");
            _infoGroup.alpha = 1f;
            for (float t = 0f; t < 0.14f; t += Time.unscaledDeltaTime)
            {
                _group.alpha = t / 0.14f;
                yield return null;
            }
            _group.alpha = 1f;
        }
        _flipped = true;
        _skip = false;
        _openedAt = Time.unscaledTime;

        if (!_replay)
        {
            Vector2 at = _info.anchoredPosition;
            bool wolfShown = !_me.IsWolf;
            for (float t = 0f; t < 0.75f; t += Time.unscaledDeltaTime)
            {
                float k = UiTheme.EaseOut(Mathf.Clamp01(t / 0.24f));
                _infoGroup.alpha = k;
                _info.anchoredPosition = at + new Vector2(Mathf.Round(-14f * (1f - k)), 0f);
                if (!wolfShown && t > 0.42f)
                {
                    wolfShown = true;
                    RevealWolf();
                }
                yield return null;
            }
            _info.anchoredPosition = at;
        }

        while (!_skip && Time.unscaledTime - _openedAt < (_replay ? 60f : AutoClose))
        {
            _hint.text = Time.unscaledTime % 1.1f < 0.75f ? "點擊畫面繼續" : string.Empty;
            yield return null;
        }
        for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
        {
            _group.alpha = 1f - t / 0.2f;
            yield return null;
        }
        Finish();
    }

    /// <summary>狼人：黑霧散去，現出原形。</summary>
    private void RevealWolf()
    {
        Sfx.Play("wolf_transform", 0.8f);
        Sprite[] smoke = WhArt.Frames("fx", "puff_dark");
        Image img = UiKit.Img(_front, smoke[0], "Smoke");
        RectTransform rt = (RectTransform)img.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -76f);
        StartCoroutine(Smoke(img, smoke));
    }

    private IEnumerator Smoke(Image img, Sprite[] frames)
    {
        for (int i = 0; i < frames.Length; i++)
        {
            img.sprite = frames[i];
            if (i == 3) _figure.SetWolfForm(true, "wolf_idle_down");
            yield return new WaitForSecondsRealtime(0.055f);
        }
        Destroy(img.gameObject);
    }

    private void ShowFront()
    {
        _face.sprite = WhArt.Get("rolecards", _me.IsWolf ? "role_front_wolf" : "role_front_traveler");
        _front.gameObject.SetActive(true);
        _halo.color = UiTheme.WithAlpha(_me.IsWolf ? UiTheme.Danger : UiTheme.Amber, 0.42f);
    }

    private IEnumerator Flip()
    {
        const float half = 0.12f;
        _hint.text = string.Empty;
        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            _card.localScale = new Vector3(Mathf.Max(0.04f, 1f - UiTheme.EaseIn(t / half)), 1f, 1f);
            yield return null;
        }
        ShowFront();
        Sfx.Play(_me.IsWolf ? "reveal_wolf" : "reveal_human", 0.95f);
        ScreenFx.Flash(UiTheme.WithAlpha(_me.IsWolf ? UiTheme.Danger : UiTheme.Hex("fff4c8"), 0.5f), 0.3f);
        for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
        {
            _card.localScale = new Vector3(Mathf.Max(0.04f, UiTheme.EaseOut(t / half)), 1f, 1f);
            yield return null;
        }
        _card.localScale = Vector3.one;
    }

    private void Update()
    {
        bool input = Input.GetMouseButtonDown(0) || (!GameInput.Typing && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || GameInput.KeyDown(KeyCode.Return, true)));
        if (input) Skip();
    }

    /// <summary>還沒翻牌就直接翻開，翻開後則收起。</summary>
    private void Skip()
    {
        if (!_flipped || Time.unscaledTime - _openedAt > 0.35f) _skip = true;
    }

    /// <summary>身分牌收起前一直由它接收 Esc，否則會在牌的背後打開設定。</summary>
    private void OnEscape()
    {
        EscapeStack.Push(OnEscape);
        Skip();
    }

    private void Finish()
    {
        Action done = _done;
        _done = null;
        Destroy(_root.gameObject);
        if (done != null) done();
    }

    private void OnDestroy()
    {
        EscapeStack.Remove(OnEscape);
        PlayerController body = GameManager.Instance != null ? GameManager.Instance.GetLocalPlayerController() : null;
        if (body != null) body.RemoveMovementLock("reveal");
    }
}
