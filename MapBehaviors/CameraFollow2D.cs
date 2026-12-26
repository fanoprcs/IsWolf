using UnityEngine;

/// <summary>
/// 像素完美俯視攝影機：
/// - 每個美術像素永遠對應整數個螢幕像素（滾輪在合理的整數倍率之間切換），畫面不糊、不抖動。
/// - 平滑跟隨後對齊螢幕像素格；跟隨目標以「相對於攝影機」的方式取整，跑動時角色不會在畫面上來回抖一格。
/// - 進入新區域、死亡切換幽靈等情況可瞬間定位；支援小幅度的像素震動。
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Camera))]
public class CameraFollow2D : MonoBehaviour
{
    public Transform target;
    public float smoothTime = 0.13f;
    public float defaultOrthoSize = 5.9f;
    public float minOrthoSize = 3.4f;
    public float maxOrthoSize = 8.0f;

    public bool useBounds = false;
    public Rect mapBounds = new Rect(-40f, -40f, 80f, 80f);

    public static CameraFollow2D Instance { get; private set; }

    /// <summary>每個美術像素佔幾個螢幕像素。</summary>
    public int PixelScale { get; private set; }

    private Camera _cam;
    private Vector2 _velocity;
    private Vector2 _smooth;
    private Vector2 _raw;
    private int _userScale;
    private float _shakeTime;
    private float _shakeLength = 1f;
    private float _shakePx;
    private int _lastHeight;

    private void Awake()
    {
        Instance = this;
        _cam = GetComponent<Camera>();
        _cam.orthographic = true;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = UiTheme.Ink;
        _smooth = transform.position;
        ApplyScale();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void SetTarget(Transform newTarget, bool snapImmediately = false)
    {
        target = newTarget;
        if (!snapImmediately || target == null) return;
        _velocity = Vector2.zero;
        _smooth = ClampToBounds(target.position);
        Place();
    }

    public void SetBounds(Rect bounds)
    {
        mapBounds = bounds;
        useBounds = true;
    }

    public void Shake(float pixels, float seconds)
    {
        if (!Settings.ShakeEnabled) return;
        _shakePx = Mathf.Max(pixels, _shakeTime > 0f ? _shakePx : 0f);
        _shakeLength = Mathf.Max(0.01f, seconds);
        _shakeTime = _shakeLength;
    }

    private static float OrthoFor(int scale)
    {
        return Screen.height / (2f * scale * WhArt.Ppu);
    }

    private int DefaultScale()
    {
        int best = 1;
        float bestScore = float.MaxValue;
        for (int s = 1; s <= 12; s++)
        {
            float score = Mathf.Abs(Mathf.Log(OrthoFor(s) / defaultOrthoSize));
            if (score < bestScore)
            {
                bestScore = score;
                best = s;
            }
        }
        return best;
    }

    private void ApplyScale()
    {
        _lastHeight = Screen.height;
        int scale = _userScale > 0 ? _userScale : DefaultScale();
        float ortho = OrthoFor(scale);
        if (ortho < minOrthoSize || ortho > maxOrthoSize)
        {
            _userScale = 0;
            scale = DefaultScale();
        }
        PixelScale = scale;
        _cam.orthographicSize = OrthoFor(scale);
    }

    /// <summary>切換縮放（step = +1 拉近、-1 拉遠），只在允許的視野範圍內。</summary>
    public void Zoom(int step)
    {
        int next = PixelScale + step;
        if (next < 1) return;
        float ortho = OrthoFor(next);
        if (ortho < minOrthoSize || ortho > maxOrthoSize) return;
        _userScale = next;
        ApplyScale();
    }

    private void Update()
    {
        if (Screen.height != _lastHeight) ApplyScale();
        if (UiRoot.PointerOverUi) return;
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.001f) Zoom(scroll > 0f ? 1 : -1);
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            Place();
            return;
        }
        Vector2 desired = ClampToBounds(target.position);
        _smooth = Vector2.SmoothDamp(_smooth, desired, ref _velocity, smoothTime, Mathf.Infinity, Mathf.Max(0.0001f, Time.deltaTime));
        Place();
    }

    private void Place()
    {
        _raw = _smooth;
        if (_shakeTime > 0f)
        {
            _shakeTime -= Time.deltaTime;
            float k = Mathf.Clamp01(_shakeTime / _shakeLength) * _shakePx;
            float t = Mathf.Floor(Time.time * 34f);
            _raw += new Vector2(Mathf.Round((Mathf.PerlinNoise(t * 0.73f, 0.1f) - 0.5f) * 2f * k), Mathf.Round((Mathf.PerlinNoise(0.7f, t * 0.61f) - 0.5f) * 2f * k)) / WhArt.Ppu;
        }
        float unit = PixelScale * WhArt.Ppu; // 螢幕像素／世界單位
        float x = (Mathf.Round(_raw.x * unit - Screen.width * 0.5f) + Screen.width * 0.5f) / unit;
        float y = (Mathf.Round(_raw.y * unit - Screen.height * 0.5f) + Screen.height * 0.5f) / unit;
        transform.position = new Vector3(x, y, transform.position.z);
        if (target != null) Sfx.MoveListener(target.position);
    }

    /// <summary>
    /// 把世界座標對齊到螢幕像素格。跟隨目標使用相對攝影機的取整，避免兩者各自取整造成的抖動。
    /// </summary>
    public Vector3 SnapToPixel(Vector3 world, bool isTarget)
    {
        float unit = PixelScale * WhArt.Ppu;
        Vector2 cam = transform.position;
        Vector2 rel = isTarget ? (Vector2)world - _raw : (Vector2)world - cam;
        float px = Mathf.Round(rel.x * unit) / unit;
        float py = Mathf.Round(rel.y * unit) / unit;
        // 攝影機中心在奇數解析度時落在半個像素，補回同樣的偏移
        float ox = (Screen.width & 1) == 1 ? 0.5f / unit : 0f;
        float oy = (Screen.height & 1) == 1 ? 0.5f / unit : 0f;
        return new Vector3(cam.x + px + ox, cam.y + py + oy, world.z);
    }

    private Vector2 ClampToBounds(Vector2 pos)
    {
        if (!useBounds || _cam == null) return pos;
        float halfH = _cam.orthographicSize;
        float halfW = halfH * Screen.width / Mathf.Max(1f, Screen.height);
        float minX = mapBounds.xMin + halfW, maxX = mapBounds.xMax - halfW;
        float minY = mapBounds.yMin + halfH, maxY = mapBounds.yMax - halfH;
        pos.x = minX <= maxX ? Mathf.Clamp(pos.x, minX, maxX) : mapBounds.center.x;
        pos.y = minY <= maxY ? Mathf.Clamp(pos.y, minY, maxY) : mapBounds.center.y;
        return pos;
    }
}
