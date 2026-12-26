using UnityEngine;
using UnityEngine.UI;

public enum BackdropMode
{
    None,
    /// <summary>暴風雪前夕的山莊外觀（主選單）。</summary>
    Title,
    /// <summary>登記櫃檯桌面（大廳）。</summary>
    Desk,
    /// <summary>壁爐交誼廳（等待房間）。</summary>
    Lounge,
    /// <summary>破曉（旅人勝利）。</summary>
    Dawn,
    /// <summary>血月（狼人勝利）。</summary>
    Blood
}

/// <summary>
/// 選單背景（跨場景常駐）：所有非對局畫面共用同一套 800x450 像素場景，切換時交叉淡入，
/// 換場景期間背景不消失，因此沒有空白畫面。
/// </summary>
public class MenuBackdrop : MonoBehaviour
{
    public const int Width = 800;
    public const int Height = 450;

    private static MenuBackdrop _i;

    private RectTransform _stage;
    private CanvasGroup _group;
    private BackdropMode _mode;
    private RectTransform _old;
    private CanvasGroup _oldGroup;
    private RectTransform _back;
    private RectTransform _front;
    private Vector2 _backPos;
    private Vector2 _frontPos;
    private Image _glow;
    private Image _glow2;
    private float _smokeTimer;
    private RectTransform _smokeRoot;
    private float _keepY;
    private float _keepAbove;

    /// <summary>目前背景的舞台（800x450，左上原點請以 Place 放置）。</summary>
    public static RectTransform Stage { get { return _i._stage; } }
    public static BackdropMode Mode { get { return _i._mode; } }
    /// <summary>前景層（隨視差移動）：站在雪地上的角色放在這裡，腳底才會與地面一起移動。</summary>
    public static RectTransform Foreground { get { return _i._front != null ? _i._front : _i._stage; } }

    private void Awake()
    {
        _i = this;
        UiRoot.Resized += Fit;
    }

    private void OnDestroy()
    {
        UiRoot.Resized -= Fit;
    }

    public static void Set(BackdropMode mode, bool instant = false)
    {
        if (_i._mode == mode) return;
        _i.Switch(mode, instant);
    }

    /// <summary>以背景美術座標（左上原點、向下為正）放置物件，錨點為底部中央。</summary>
    public static T Place<T>(T target, float x, float y) where T : Component
    {
        RectTransform rt = (RectTransform)target.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(Mathf.Round(x), -Mathf.Round(y));
        return target;
    }

    /// <summary>目前視窗可見的背景範圍（背景美術座標）。</summary>
    public static Rect VisibleArea
    {
        get
        {
            float s = BackgroundScale();
            float w = Screen.width / s, h = Screen.height / s;
            float below = _i._stage != null ? -_i._stage.anchoredPosition.y / PixelRatio : (Height - h) * 0.5f;
            return new Rect((Width - w) * 0.5f, Height - below - h, w, h);
        }
    }

    /// <summary>背景美術座標 → 介面座標（左下原點）。</summary>
    public static Vector2 ToUi(Vector2 art)
    {
        return _i._stage.anchoredPosition + new Vector2(art.x, Height - art.y) * PixelRatio;
    }

    /// <summary>背景像素相對介面像素的倍率（視窗很小時背景會放得比介面大）。</summary>
    public static float PixelRatio { get { return (float)BackgroundScale() / UiRoot.Scale; } }

    private static int BackgroundScale()
    {
        int s = UiRoot.Scale;
        while (Width * s < Screen.width || Height * s < Screen.height) s++;
        return s;
    }

    /// <summary>
    /// 目前背景中高度 y 以上的內容，必須顯示在介面底部 clearance 像素之上。
    /// 視窗比例特殊時背景會裁掉上下，用這個避免角色落到聊天框後面；切換背景時自動失效。
    /// </summary>
    public static void KeepAbove(float y, float clearance)
    {
        _i._keepY = y;
        _i._keepAbove = clearance;
        FitStage(_i._stage, y, clearance);
    }

    private void Fit()
    {
        FitStage(_stage, _keepY, _keepAbove);
        FitStage(_old);
    }

    /// <summary>把 800x450 的舞台鋪滿視窗並置中；keepY、clearance 的意義同 KeepAbove。</summary>
    public static void FitStage(RectTransform stage, float keepY = 0f, float clearance = 0f)
    {
        if (stage == null) return;
        float k = PixelRatio;
        stage.localScale = new Vector3(k, k, 1f);
        // 以整數螢幕像素置中，避免背景與介面像素錯位
        float w = Width * k, h = Height * k;
        float sw = (float)Screen.width / UiRoot.Scale, sh = (float)Screen.height / UiRoot.Scale;
        stage.anchorMin = stage.anchorMax = Vector2.zero;
        stage.pivot = Vector2.zero;
        float y = Mathf.Min(0f, Mathf.Max((sh - h) * 0.5f, clearance - (Height - keepY) * k));
        stage.anchoredPosition = new Vector2(Mathf.Round((sw - w) * 0.5f), Mathf.Round(y));
    }

    private void Switch(BackdropMode mode, bool instant)
    {
        if (_old != null) Destroy(_old.gameObject);
        _old = _stage;
        _oldGroup = _group;
        _stage = null;
        _group = null;
        _back = _front = null;
        _backPos = _frontPos = Vector2.zero;
        _glow = _glow2 = null;
        _smokeRoot = null;
        _keepY = _keepAbove = 0f;
        _mode = mode;
        if (mode != BackdropMode.None)
        {
            _stage = UiKit.Node(UiRoot.FullLayer(UiLayer.Backdrop), "Stage_" + mode);
            _stage.sizeDelta = new Vector2(Width, Height);
            FitStage(_stage);
            _group = UiKit.Group(_stage);
            _group.alpha = instant || _old == null ? 1f : 0f;
            Build(mode);
        }
        if (instant && _old != null)
        {
            Destroy(_old.gameObject);
            _old = null;
        }
    }

    private RectTransform Layer(string background)
    {
        Image img = UiKit.Img(_stage, WhArt.Background(background), background);
        return (RectTransform)UiKit.At(img, Anchor.TopLeft, 0f, 0f, Width, Height).transform;
    }

    private void Build(BackdropMode mode)
    {
        switch (mode)
        {
            case BackdropMode.Title:
                BuildExterior("night", 150);
                break;
            case BackdropMode.Dawn:
                BuildExterior("dawn", 40);
                break;
            case BackdropMode.Blood:
                BuildExterior("blood", 110);
                break;
            case BackdropMode.Desk:
                Layer("desk");
                // 桌面小物放在登記簿之外的左右邊緣，只有寬螢幕看得到，不會被書本切掉一半
                _glow = Glow(new Color(1f, 0.66f, 0.3f), 48f, 92f, 300f);
                Place(UiSpriteAnim.Create(_stage, "desk_items", "candle", 0.13f), 48f, 150f).Image.rectTransform.pivot = new Vector2(0.5f, 0f);
                Prop("inkwell", 752f, 150f);
                Prop("bell", 752f, 330f);
                break;
            case BackdropMode.Lounge:
                Layer("lounge");
                RectTransform fire = (RectTransform)UiSpriteAnim.Create(_stage, "props", "fireplace", 0.12f).transform;
                UiKit.At(fire, Anchor.TopLeft, 362f, -96f, fire.sizeDelta.x, fire.sizeDelta.y);
                _glow = Glow(new Color(1f, 0.55f, 0.22f), 400f, 170f, 330f);
                _glow2 = Glow(new Color(1f, 0.78f, 0.4f), 128f, 118f, 130f);
                break;
        }
    }

    private void Prop(string sprite, float x, float y)
    {
        RectTransform rt = Place(UiKit.Img(_stage, WhArt.Get("desk_items", sprite), sprite), x, y).rectTransform;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    private void BuildExterior(string key, int snow)
    {
        Layer(key + "_sky");
        ScrollBand.Create(_stage, key + "_clouds", 0f, 3.2f);
        _back = Layer(key + "_back");
        _smokeRoot = UiKit.Fill(UiKit.Node(_stage, "Smoke"));
        _front = Layer(key + "_front");
        SnowGraphic.Create(_stage, snow, -24f, 34f).color = new Color(0.93f, 0.96f, 1f, 0.9f);
        for (int i = 0; i < 5; i++) SpawnSmoke(i * 1.1f);
    }

    private Image Glow(Color color, float x, float y, float size)
    {
        Image img = UiKit.Img(_stage, WhArt.Ui("glow"), "Glow");
        img.color = UiTheme.WithAlpha(color, 0.16f);
        RectTransform rt = (RectTransform)img.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = new Vector2(x, -y);
        return img;
    }

    private void SpawnSmoke(float age)
    {
        if (_smokeRoot == null) return;
        bool left = Random.value < 0.45f;
        Image img = UiKit.Img(_smokeRoot, WhArt.Frames("fx", "puff_snow")[0], "Puff");
        Place(img, left ? 530f : 639f, left ? 154f : 136f);
        img.gameObject.AddComponent<ChimneyPuff>().Age = age;
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_group != null && _group.alpha < 1f) _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, dt / 0.35f);
        if (_old != null)
        {
            if (_stage == null) _oldGroup.alpha = Mathf.MoveTowards(_oldGroup.alpha, 0f, dt / 0.35f);
            if ((_stage != null && _group.alpha >= 1f) || (_stage == null && _oldGroup.alpha <= 0f))
            {
                Destroy(_old.gameObject);
                _old = null;
            }
        }
        if (_stage == null) return;

        float flicker = 0.82f + 0.18f * Mathf.PerlinNoise(Time.unscaledTime * 5.5f, 0.3f);
        if (_glow != null) _glow.color = UiTheme.WithAlpha(_glow.color, 0.2f * Mathf.Round(flicker * 12f) / 12f);
        if (_glow2 != null) _glow2.color = UiTheme.WithAlpha(_glow2.color, 0.16f);

        if (_back != null)
        {
            Rect area = VisibleArea;
            float margin = Mathf.Min(area.xMin, area.yMin);
            Vector2 m = new Vector2(Mathf.Clamp01(Input.mousePosition.x / Mathf.Max(1, Screen.width)) - 0.5f, Mathf.Clamp01(Input.mousePosition.y / Mathf.Max(1, Screen.height)) - 0.5f);
            Shift(_back, ref _backPos, m, Mathf.Clamp(margin, 0f, 3f), dt);
            Shift(_front, ref _frontPos, m, Mathf.Clamp(margin, 0f, 7f), dt);
            if (_smokeRoot != null) _smokeRoot.anchoredPosition = _back.anchoredPosition;
            _smokeTimer -= dt;
            if (_smokeTimer <= 0f)
            {
                _smokeTimer = Random.Range(0.7f, 1.2f);
                SpawnSmoke(0f);
            }
        }
    }

    /// <summary>滑鼠視差：以浮點累積、以整數像素呈現。</summary>
    private static void Shift(RectTransform layer, ref Vector2 pos, Vector2 mouse, float amount, float dt)
    {
        Vector2 goal = new Vector2(-mouse.x * 2f * amount, -mouse.y * amount);
        pos = Vector2.MoveTowards(pos, goal, dt * 14f);
        layer.anchoredPosition = new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y));
    }
}

/// <summary>煙囪飄出的煙：逐幀擴散並隨風上升。</summary>
public class ChimneyPuff : MonoBehaviour
{
    public float Age;
    private const float Life = 5.2f;
    private Image _img;
    private Vector2 _home;
    private float _drift;

    private void Start()
    {
        _img = GetComponent<Image>();
        _home = _img.rectTransform.anchoredPosition;
        _drift = Random.Range(0.8f, 1.25f);
        Update();
    }

    private void Update()
    {
        Age += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        float k = Age / Life;
        if (k >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        Sprite[] frames = WhArt.Frames("fx", "puff_snow");
        _img.sprite = frames[Mathf.Min(frames.Length - 1, Mathf.FloorToInt(k * frames.Length))];
        _img.color = new Color(0.78f, 0.76f, 0.9f, 0.34f * Mathf.Min(1f, k * 6f) * (1f - k));
        _img.rectTransform.anchoredPosition = _home + new Vector2(Mathf.Round(-34f * k * k * _drift), Mathf.Round(46f * k));
    }
}
