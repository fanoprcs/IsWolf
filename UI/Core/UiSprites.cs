using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>在介面上循環播放圖集畫格（蠟燭、壁爐、等待指示…）。</summary>
public class UiSpriteAnim : MonoBehaviour
{
    private Image _img;
    private Sprite[] _frames;
    private float _seconds;
    private float _offset;

    public static UiSpriteAnim Create(Transform parent, string atlas, string anim, float frameSeconds, string name = null)
    {
        Sprite[] frames = WhArt.Frames(atlas, anim);
        Image img = UiKit.Img(parent, frames[0], name ?? anim);
        UiSpriteAnim a = img.gameObject.AddComponent<UiSpriteAnim>();
        a._img = img;
        a._frames = frames;
        a._seconds = frameSeconds;
        a._offset = UnityEngine.Random.value * frames.Length * frameSeconds;
        return a;
    }

    public Image Image { get { return _img; } }

    private void Update()
    {
        _img.sprite = _frames[Mathf.FloorToInt((Time.unscaledTime + _offset) / _seconds) % _frames.Length];
    }
}

/// <summary>
/// 介面版角色播放器：與場景角色共用同一份動畫表與節奏（大廳、載入畫面、投票結果、結算）。
/// 錨點固定在腳底中心，換動作不會跳位。
/// </summary>
public class UiCharacter : MonoBehaviour
{
    private Image _body;
    private Image _shadow;
    private ClipSheet _sheet;
    private SpriteClip _clip;
    private SpriteClip _after;
    private Action _done;
    private float _time;

    public int Skin { get; private set; }
    /// <summary>是否以狼人形態顯示。</summary>
    public bool WolfForm { get; private set; }
    public float Speed = 1f;
    public string Current { get { return _clip != null ? _clip.Name : string.Empty; } }
    public Image Body { get { return _body; } }

    public static UiCharacter Create(Transform parent, int skin, string name = "Character")
    {
        RectTransform rt = UiKit.Node(parent, name);
        rt.sizeDelta = Vector2.zero;
        UiCharacter c = rt.gameObject.AddComponent<UiCharacter>();
        c._shadow = UiKit.Img(rt, WhArt.Fx("shadow"), "Shadow");
        c._shadow.color = new Color(1f, 1f, 1f, 0.5f);
        c._body = UiKit.Img(rt, null, "Body");
        c.SetSkin(skin);
        c.Play("idle_down");
        c._time = UnityEngine.Random.value * 2f;
        return c;
    }

    public void SetSkin(int skin)
    {
        skin = WhArt.ClampSkin(skin);
        if (Skin == skin) return;
        Skin = skin;
        Bind(_clip != null ? _clip.Name : "idle_down");
    }

    /// <summary>在人形與狼形之間切換（狼形的動作名稱以 wolf_ 開頭）。</summary>
    public void SetWolfForm(bool wolf, string clip)
    {
        if (WolfForm == wolf) return;
        WolfForm = wolf;
        _after = null;
        _done = null;
        _time = 0f;
        Bind(clip);
    }

    private void Bind(string clip)
    {
        _sheet = WolfForm ? WhArt.Wolf(Skin) : WhArt.Character(Skin);
        _clip = _sheet.Get(clip);
        RectTransform rt = (RectTransform)_body.transform;
        rt.sizeDelta = new Vector2(_sheet.FrameWidth, _sheet.FrameHeight);
        rt.pivot = new Vector2((float)_sheet.PivotPx.x / _sheet.FrameWidth, (float)_sheet.PivotPx.y / _sheet.FrameHeight);
        rt.anchoredPosition = Vector2.zero;
        Paint();
    }

    public void SetShadow(bool on)
    {
        _shadow.gameObject.SetActive(on);
    }

    /// <summary>循環播放；已在播放同一動作時不重置。</summary>
    public void Play(string clip)
    {
        _done = null;
        SpriteClip next = _sheet.Get(clip);
        if (next == null) return;
        _after = null;
        if (_clip == next) return;
        _clip = next;
        _time = 0f;
        Paint();
    }

    /// <summary>播放一次後接續另一個循環動作。</summary>
    public void PlayOnce(string clip, string then, Action done = null)
    {
        SpriteClip next = _sheet.Get(clip);
        if (next == null) return;
        _clip = next;
        _after = _sheet.Get(then);
        _done = done;
        _time = 0f;
        Paint();
    }

    public void Flip(bool left)
    {
        _body.transform.localScale = new Vector3(left ? -1f : 1f, 1f, 1f);
    }

    public Color Tint
    {
        set { _body.color = value; }
    }

    private void Update()
    {
        if (_clip == null) return;
        _time += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * Speed;
        if (_after != null && _time >= _clip.Length)
        {
            _clip = _after;
            _after = null;
            _time = 0f;
            Action done = _done;
            _done = null;
            if (done != null) done();
        }
        Paint();
    }

    private void Paint()
    {
        if (_clip == null) return;
        _body.sprite = _clip.At(_after != null ? Mathf.Min(_time, _clip.Length - 0.001f) : _time);
        _body.enabled = _body.sprite != null;
    }
}

/// <summary>介面用飄雪：單一網格繪製所有雪花，位置取整像素，三層深度。</summary>
public class SnowGraphic : MaskableGraphic
{
    public int Count = 150;
    public float Wind = -26f;
    public float Fall = 38f;

    private float _time;

    public static SnowGraphic Create(Transform parent, int count, float wind, float fall)
    {
        RectTransform rt = UiKit.Fill(UiKit.Node(parent, "Snow"));
        SnowGraphic s = rt.gameObject.AddComponent<SnowGraphic>();
        s.raycastTarget = false;
        s.Count = count;
        s.Wind = wind;
        s.Fall = fall;
        return s;
    }

    private void Update()
    {
        _time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        SetVerticesDirty();
    }

    private static float Hash(int n, float k)
    {
        float v = Mathf.Sin(n * 12.9898f + k * 78.233f) * 43758.547f;
        return v - Mathf.Floor(v);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        if (r.width < 1f || r.height < 1f) return;
        for (int i = 0; i < Count; i++)
        {
            int layer = i % 5 == 0 ? 2 : i % 2;
            float speed = 0.55f + 0.35f * layer;
            float sway = Mathf.Sin(_time * (0.6f + Hash(i, 3f)) + i) * 5f;
            float x = Mathf.Repeat(Hash(i, 1f) * r.width + _time * Wind * speed + sway, r.width);
            float y = r.height - Mathf.Repeat(Hash(i, 2f) * r.height + _time * Fall * speed * (0.85f + 0.3f * Hash(i, 4f)), r.height);
            int size = layer == 2 ? 2 : 1;
            float px = Mathf.Floor(r.xMin + x), py = Mathf.Floor(r.yMin + y);
            Color32 c = color * new Color(1f, 1f, 1f, 0.42f + 0.24f * layer);
            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(px, py), c, Vector2.zero);
            vh.AddVert(new Vector3(px, py + size), c, Vector2.up);
            vh.AddVert(new Vector3(px + size, py + size), c, Vector2.one);
            vh.AddVert(new Vector3(px + size, py), c, Vector2.right);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }
    }
}

/// <summary>水平無縫捲動的背景帶（雲層、雪原、樹林）。</summary>
public class ScrollBand : MonoBehaviour
{
    public float Speed;
    private RectTransform[] _parts;
    private float _width;
    private float _offset;

    public static ScrollBand Create(Transform parent, string background, float y, float speed)
    {
        Sprite sprite = WhArt.Background(background);
        RectTransform rt = UiKit.Node(parent, background);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = sprite.rect.size;
        rt.anchoredPosition = new Vector2(0f, -y);
        ScrollBand band = rt.gameObject.AddComponent<ScrollBand>();
        band.Speed = speed;
        band._width = sprite.rect.width;
        band._parts = new RectTransform[2];
        for (int i = 0; i < 2; i++)
        {
            Image img = UiKit.Img(rt, sprite, "Part" + i);
            band._parts[i] = (RectTransform)UiKit.At(img, Anchor.TopLeft, 0f, 0f, sprite.rect.width, sprite.rect.height).transform;
        }
        return band;
    }

    private void Update()
    {
        _offset = Mathf.Repeat(_offset + Speed * Mathf.Min(Time.unscaledDeltaTime, 0.05f), _width);
        float x = Mathf.Floor(_offset);
        _parts[0].anchoredPosition = new Vector2(x, 0f);
        _parts[1].anchoredPosition = new Vector2(x - _width, 0f);
    }
}

/// <summary>介面上的一次性煙霧（更換外觀、入場）。</summary>
public class UiPuff : MonoBehaviour
{
    private Image _img;
    private Sprite[] _frames;
    private float _t;

    public static void Create(Transform parent, float x, float y, string anim = "puff")
    {
        Sprite[] frames = WhArt.Frames("fx", anim);
        Image img = UiKit.Img(parent, frames[0], "Puff");
        MenuBackdrop.Place(img, x, y);
        UiPuff p = img.gameObject.AddComponent<UiPuff>();
        p._img = img;
        p._frames = frames;
    }

    private void Update()
    {
        _t += Time.unscaledDeltaTime;
        int i = Mathf.FloorToInt(_t / 0.055f);
        if (i >= _frames.Length)
        {
            Destroy(gameObject);
            return;
        }
        _img.sprite = _frames[i];
    }
}
