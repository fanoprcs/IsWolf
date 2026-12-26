using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>載入畫面上的一名旅人。</summary>
public struct Traveller
{
    public int Skin;
    public bool Ready;
}

/// <summary>
/// 載入／連線／等待／失敗的共用畫面（跨場景常駐）：
/// 旅人在雪夜中朝山莊前進，下方顯示真實進度與狀態；失敗時角色停下，提供重試與返回。
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    private static readonly string[] Tips =
    {
        "夜裡敲門的人是誰，只有房內的人看得到名字。",
        "從房內往外看，走廊上的人只剩一道黑影。",
        "被狼人破壞過的門會留下爪痕，白天記得查看。",
        "山莊大門入夜後會自動上鎖，門外的人撐不過天亮。",
        "狼人無法直接打開大門，只能消耗當晚唯一一次破門。",
        "醫生不分晝夜都能驗屍，屍體不會說謊。",
        "搬運屍體時會走得很慢，別在走廊逗留太久。",
        "獵人的銀彈只有一發，開槍的瞬間身分就會曝光。",
        "工程師每晚能連上一間客房的電腦，回話的不一定是住客。",
        "撐到第五天的白天，只要旅人比狼人多就贏了。",
        "狼人領袖倒下後，破門的能力會由另一隻狼繼承。",
        "會議上過半數倖存者同意，就能提前開始投票。"
    };

    private static LoadingScreen _i;

    private RectTransform _full;
    private RectTransform _safe;
    private CanvasGroup _groupA;
    private CanvasGroup _groupB;
    private RectTransform _stage;
    private ScrollBand[] _bands;
    private readonly List<UiCharacter> _walkers = new List<UiCharacter>();
    private readonly List<Image> _ticks = new List<Image>();
    private Text _title;
    private Text _status;
    private Text _dots;
    private Text _tip;
    private Text _percent;
    private PixelBar _bar;
    private RectTransform _panel;
    private RectTransform _failPanel;
    private Text _failTitle;
    private Text _failMessage;
    private PixelButton _retry;
    private PixelButton _back;
    private Action _onRetry;
    private Action _onBack;
    private float _shownAt;
    private float _target;
    private float _value;
    private float _tipAt;
    private float _tipHeight = 16f;
    private bool _visible;
    private bool _hiding;

    public static bool Visible { get { return _i != null && _i._visible; } }
    public static bool Failed { get { return Visible && _i._failPanel.gameObject.activeSelf; } }

    private void Awake()
    {
        _i = this;
        Build();
        UiRoot.Resized += Fit;
        _full.gameObject.SetActive(false);
        _safe.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        UiRoot.Resized -= Fit;
    }

    // ---------- 對外 ----------

    public static void Show(string title, string status, bool progress = false)
    {
        _i.ShowInternal(title, status, progress);
    }

    public static void SetProgress(float value, string status)
    {
        if (!Visible) return;
        _i._target = Mathf.Clamp01(value);
        _i.SetStatus(status);
    }

    public static void SetTravellers(IList<Traveller> list)
    {
        if (Visible) _i.ArrangeWalkers(list);
    }

    /// <summary>揭開載入畫面（至少顯示 0.9 秒，避免一閃而過）。</summary>
    public static void Hide(Wipe wipe = Wipe.Snow, Action done = null)
    {
        if (!Visible)
        {
            ScreenFx.Reveal(Wipe.Dissolve, UiTheme.Screen, done);
            return;
        }
        if (_i._hiding) return;
        _i._hiding = true;
        _i.StartCoroutine(_i.HideRoutine(wipe, done));
    }

    /// <summary>顯示失敗狀態。retry 為 null 時只提供返回。</summary>
    public static void Fail(string title, string message, string retryLabel, Action retry, string backLabel, Action back)
    {
        if (!Visible) _i.ShowInternal(title, string.Empty, false);
        _i.ShowFailure(title, message, retryLabel, retry, backLabel, back);
    }

    // ---------- 建置 ----------

    private void Build()
    {
        _full = UiKit.Fill(UiKit.Node(UiRoot.FullLayer(UiLayer.Cover), "Loading"));
        _groupA = UiKit.Group(_full);
        UiKit.Fill(UiKit.Solid(_full, UiTheme.Ink, "Ink", true));
        _stage = UiKit.Node(_full, "Stage");
        _stage.sizeDelta = new Vector2(MenuBackdrop.Width, MenuBackdrop.Height);
        UiKit.At(UiKit.Img(_stage, WhArt.Background("night_sky"), "Sky"), Anchor.TopLeft, 0f, 0f, 800f, 450f);
        _bands = new[]
        {
            ScrollBand.Create(_stage, "night_clouds", 0f, -5f),
            ScrollBand.Create(_stage, "trail_trees", 158f, -34f),
            ScrollBand.Create(_stage, "trail_ground", 276f, -87.5f)
        };
        UiKit.At(UiKit.Solid(_stage, UiTheme.Hex("6673ad"), "GroundFill"), Anchor.TopLeft, 0f, -394f, 800f, 60f);

        _safe = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Cover), "LoadingUi"));
        _groupB = UiKit.Group(_safe);
        _title = UiKit.Outlined(UiKit.Label(_safe, string.Empty, UiTheme.Gold, TextAnchor.MiddleCenter, UiTheme.Title, "Title"));
        _title.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(_title, Anchor.Top, 0f, -46f, 400f, 32f);

        Image panel = UiKit.Panel(_safe, "panel_hud", "Status", false);
        _panel = UiKit.At((RectTransform)panel.transform, Anchor.Bottom, 0f, 20f, 380f, 62f);
        _status = UiKit.Label(_panel, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleCenter, UiTheme.Body, "Status");
        UiKit.At(_status, Anchor.Top, 0f, -7f, 340f, 16f);
        _dots = UiKit.Label(_panel, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft, UiTheme.Body, "Dots");
        UiKit.At(_dots, Anchor.TopLeft, 0f, -7f, 20f, 16f);
        _bar = UiKit.Bar(_panel, "bar_amber", "Bar");
        UiKit.At(_bar, Anchor.Top, -14f, -25f, 300f, 14f);
        _percent = UiKit.Label(_panel, string.Empty, UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Body, "Percent");
        UiKit.At(_percent, Anchor.Top, 158f, -24f, 34f, 16f);
        _tip = UiKit.Label(_panel, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleCenter, UiTheme.Body, "Tip");
        UiKit.At(_tip, Anchor.Bottom, 0f, 6f, 368f, 16f);

        Image fail = UiKit.Panel(_safe, "panel_wood", "Failure");
        // 放在上半部，讓停在雪地裡的旅人仍看得見
        _failPanel = UiKit.At((RectTransform)fail.transform, Anchor.Top, 0f, -58f, 360f, 118f);
        UiKit.At(UiKit.Icon(_failPanel, "wifi_off"), Anchor.TopLeft, 20f, -19f, 16f, 16f);
        _failTitle = UiKit.Label(_failPanel, string.Empty, UiTheme.Danger, TextAnchor.UpperLeft, UiTheme.Body, "Title");
        UiKit.At(_failTitle, Anchor.TopLeft, 42f, -20f, 300f, 16f);
        _failMessage = UiKit.Label(_failPanel, string.Empty, UiTheme.Paper, TextAnchor.UpperLeft, UiTheme.Body, "Message");
        UiKit.At(_failMessage, Anchor.TopLeft, 20f, -40f, 320f, 34f);
        _back = UiKit.Button(_failPanel, ButtonStyle.Secondary, "返回", "left", () => Run(_onBack), "Btn_LoadBack");
        UiKit.At(_back, Anchor.BottomRight, -132f, 16f, 104f, 26f);
        _back.ClickSound = "ui_back";
        _retry = UiKit.Button(_failPanel, ButtonStyle.Primary, "再試一次", "refresh", () => Run(_onRetry), "Btn_LoadRetry");
        UiKit.At(_retry, Anchor.BottomRight, -20f, 16f, 104f, 26f);
        _failPanel.gameObject.SetActive(false);
        Fit();
    }

    private void Fit()
    {
        // 旅人的腳底（雪地 323 高度）永遠站在狀態列上方
        MenuBackdrop.FitStage(_stage, 323f, 86f);
    }

    // ---------- 狀態 ----------

    private void ShowInternal(string title, string status, bool progress)
    {
        bool fresh = !_visible;
        _visible = true;
        _title.text = title;
        SetStatus(status);
        _failPanel.gameObject.SetActive(false);
        _panel.gameObject.SetActive(true);
        _bar.gameObject.SetActive(progress);
        _percent.gameObject.SetActive(progress);
        FitPanel();
        foreach (ScrollBand b in _bands) b.enabled = true;
        if (!fresh)
        {
            foreach (UiCharacter c in _walkers) c.Play("walk_right");
            return;
        }
        _value = _target = 0f;
        _bar.Value = 0f;
        _shownAt = Time.unscaledTime;
        _full.gameObject.SetActive(true);
        _safe.gameObject.SetActive(true);
        _groupA.alpha = _groupB.alpha = ScreenFx.Covered ? 1f : 0f;
        ArrangeWalkers(new[] { new Traveller { Skin = PlayerSkins.Preferred } });
        NextTip();
        ToastLayer.Clear();
        TooltipLayer.HideAll();
        if (ScreenFx.Covered) ScreenFx.Reveal();
        if (SnowOf(_stage) == null) SnowGraphic.Create(_stage, 170, -46f, 40f).color = new Color(0.93f, 0.96f, 1f, 0.95f);
    }

    private static SnowGraphic SnowOf(Transform t)
    {
        return t.GetComponentInChildren<SnowGraphic>(true);
    }

    private void SetStatus(string status)
    {
        if (status == null || _status.text == status) return;
        _status.text = status;
        float half = UiKit.TextWidth(status) * 0.5f;
        ((RectTransform)_dots.transform).anchoredPosition = new Vector2(Mathf.Round(_panel.sizeDelta.x * 0.5f + half + 1f), -7f);
    }

    private void NextTip()
    {
        _tipAt = Time.unscaledTime + 4.5f;
        _tipHeight = Mathf.Max(16f, UiKit.Flow(_tip, Tips[UnityEngine.Random.Range(0, Tips.Length)], 356f));
        FitPanel();
    }

    /// <summary>狀態列高度依提示行數與是否有進度條而定。</summary>
    private void FitPanel()
    {
        UiKit.At(_panel, Anchor.Bottom, 0f, 20f, 380f, (_bar.gameObject.activeSelf ? 46f : 30f) + _tipHeight);
        UiKit.At(_tip, Anchor.Bottom, 0f, 6f, 368f, _tipHeight);
    }

    private void ArrangeWalkers(IList<Traveller> list)
    {
        while (_walkers.Count < list.Count)
        {
            UiCharacter c = UiCharacter.Create(_stage, 1, "Walker" + _walkers.Count);
            Image tick = UiKit.Icon(c.transform, "check", "Ready");
            UiKit.At(tick, Anchor.Center, 0f, 58f, 16f, 16f);
            _walkers.Add(c);
            _ticks.Add(tick);
        }
        float gap = Mathf.Min(40f, 300f / Mathf.Max(1, list.Count));
        for (int i = 0; i < _walkers.Count; i++)
        {
            bool on = i < list.Count;
            _walkers[i].gameObject.SetActive(on);
            if (!on) continue;
            _walkers[i].SetSkin(list[i].Skin);
            float x = 400f - (list.Count - 1) * gap * 0.5f + (list.Count - 1 - i) * gap;
            MenuBackdrop.Place(_walkers[i], x, 316f + (i % 2) * 7f);
            if (!Failed) _walkers[i].Play("walk_right");
            _ticks[i].enabled = list[i].Ready;
        }
        SnowGraphic snow = SnowOf(_stage);
        if (snow != null) snow.transform.SetAsLastSibling();
    }

    private void ShowFailure(string title, string message, string retryLabel, Action retry, string backLabel, Action back)
    {
        _onRetry = retry;
        _onBack = back;
        _title.text = string.Empty;
        _failTitle.text = title;
        _failMessage.text = message;
        _retry.gameObject.SetActive(retry != null);
        if (retry != null) _retry.Label = retryLabel;
        _back.Label = backLabel;
        UiKit.At(_back, Anchor.BottomRight, retry != null ? -132f : -20f, 16f, 104f, 26f);
        _panel.gameObject.SetActive(false);
        PanelMotion.Open(_failPanel);
        foreach (ScrollBand b in _bands) b.enabled = b.Speed > -10f;
        foreach (UiCharacter c in _walkers) c.Play("cold_right");
        Sfx.Play("ui_error", 0.8f);
    }

    private static void Run(Action a)
    {
        if (a != null) a();
    }

    private IEnumerator HideRoutine(Wipe wipe, Action done)
    {
        _target = 1f;
        while (Time.unscaledTime - _shownAt < 0.9f || (_bar.gameObject.activeSelf && _value < 0.995f)) yield return null;
        ScreenFx.Cover(wipe, 0.26f);
        yield return ScreenFx.Settle();
        _full.gameObject.SetActive(false);
        _safe.gameObject.SetActive(false);
        _visible = false;
        _hiding = false;
        yield return null;
        ScreenFx.Reveal(wipe, 0.34f, done);
    }

    private void Update()
    {
        if (!_visible) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_groupA.alpha < 1f) _groupA.alpha = _groupB.alpha = Mathf.MoveTowards(_groupA.alpha, 1f, dt / 0.2f);
        _value = Mathf.MoveTowards(_value, _target, dt * (_hiding ? 2.5f : 0.9f));
        _bar.Value = _value;
        _percent.text = Mathf.RoundToInt(_value * 100f) + "%";
        _dots.text = new string('.', Mathf.FloorToInt(Time.unscaledTime * 2.5f) % 4);
        if (Time.unscaledTime > _tipAt) NextTip();
    }
}
