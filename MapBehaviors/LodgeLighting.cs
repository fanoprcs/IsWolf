using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>一組環境光設定（各分類的環境色＋光源強度＋整體色調）。</summary>
public struct LightMood
{
    public Color Cap;
    public Color Outdoors;
    public Color Room;
    public Color Public;
    public float LightPower;
    public Color Grade;      // rgb 染色、a 飽和度
    public float Vignette;
    public float Snow;
    public float Wind;
    public float Mist;

    public static LightMood Lerp(LightMood a, LightMood b, float t)
    {
        LightMood m;
        m.Cap = Color.LerpUnclamped(a.Cap, b.Cap, t);
        m.Outdoors = Color.LerpUnclamped(a.Outdoors, b.Outdoors, t);
        m.Room = Color.LerpUnclamped(a.Room, b.Room, t);
        m.Public = Color.LerpUnclamped(a.Public, b.Public, t);
        m.LightPower = Mathf.LerpUnclamped(a.LightPower, b.LightPower, t);
        m.Grade = Color.LerpUnclamped(a.Grade, b.Grade, t);
        m.Vignette = Mathf.LerpUnclamped(a.Vignette, b.Vignette, t);
        m.Snow = Mathf.LerpUnclamped(a.Snow, b.Snow, t);
        m.Wind = Mathf.LerpUnclamped(a.Wind, b.Wind, t);
        m.Mist = Mathf.LerpUnclamped(a.Mist, b.Mist, t);
        return m;
    }
}

/// <summary>可由外部控制的動態光源（門縫光、玩家提燈、槍口火光…）。</summary>
public sealed class LodgeLight
{
    public Vector2 World;
    public float RadiusPx;
    public Color Color;
    public float Intensity;
    public int Flicker;       // 0 無、1 火焰、2 檯燈、3 螢幕／水光
    public byte Class;        // 0 = 不限分類（只受可見度限制）
    public bool Cone;
    public bool Enabled = true;
    public float Fade = 1f;
    internal float Seed;
}

/// <summary>
/// 山莊光照與視野渲染（掛在主攝影機）。把「靜態場景的明暗」與「動態資訊的可見性」徹底分開：
/// - 靜態場景：每格一個環境色，經雙線性取樣形成柔和邊界；房間顯示／隱藏以 0.35 秒漸變，
///   看不見的房間只留下極暗的「記憶輪廓」，且完全不受室內燈光影響。
/// - 動態資訊（玩家、屍體、名牌、電腦狀態）不在這裡處理，由 NightMask 依規則直接關閉繪製，
///   因此無論環境色多亮都不可能外洩。
/// </summary>
[RequireComponent(typeof(Camera))]
public class LodgeLighting : MonoBehaviour
{
    public static LodgeLighting Instance { get; private set; }

    private const float RevealSeconds = 0.35f;
    private static readonly Color Memory = new Color(0.125f, 0.115f, 0.215f, 1f);

    private Camera _cam;
    private Material _mat;
    private LodgePlan _plan;
    private Texture2D _ambientTex;
    private Texture2D _classTex;
    private Color32[] _ambientPixels;
    private readonly Color32[] _palette = new Color32[LodgePlan.ClassCount];
    private RenderTexture _lightRt;
    private CommandBuffer _cb;
    private Mesh _quad;
    private Mesh _lightMesh;

    private readonly List<LodgeLight> _lights = new List<LodgeLight>();
    private readonly List<Vector3> _verts = new List<Vector3>();
    private readonly List<Color> _cols = new List<Color>();
    private readonly List<Vector2> _uvs = new List<Vector2>();
    private readonly List<Vector2> _uv2s = new List<Vector2>();
    private readonly List<int> _tris = new List<int>();

    private readonly float[] _reveal = new float[GameConfig.MaxRooms + 1];
    private readonly float[] _revealTarget = new float[GameConfig.MaxRooms + 1];
    private float _outsideDim;
    private float _outsideDimTarget;
    private LightMood _mood;
    private LightMood _moodFrom;
    private LightMood _moodTo;
    private float _moodT = 1f;
    private float _moodSeconds = 1f;
    private bool _ambientDirty = true;

    private float _ghost;
    private float _ghostTarget;
    private float _danger;
    private Rect _viewPx;
    private RectInt _rtPx;

    private void Awake()
    {
        Instance = this;
        _cam = GetComponent<Camera>();
        _cam.allowMSAA = false;
        _cam.allowHDR = false;
        _mat = new Material(WhArt.LoadShader("WhLighting"));
        _cb = new CommandBuffer { name = "WH Lodge Lights" };
        _quad = new Mesh { name = "WH Ambient Quad" };
        _quad.MarkDynamic();
        _lightMesh = new Mesh { name = "WH Lights" };
        _lightMesh.MarkDynamic();
        for (int i = 0; i < _reveal.Length; i++) _reveal[i] = _revealTarget[i] = 1f;
        _mood = _moodFrom = _moodTo = Moods.Night;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_lightRt != null) _lightRt.Release();
        if (_cb != null) _cb.Release();
        Destroy(_mat);
        Destroy(_quad);
        Destroy(_lightMesh);
        Destroy(_ambientTex);
        Destroy(_classTex);
    }

    // ---------- 設定 ----------

    public void Configure(LodgePlan plan)
    {
        _plan = plan;
        _lights.Clear();
        Destroy(_ambientTex);
        Destroy(_classTex);

        _ambientTex = new Texture2D(plan.cols, plan.rows, TextureFormat.RGBA32, false, true)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "WH Ambient"
        };
        _ambientPixels = new Color32[plan.cols * plan.rows];

        _classTex = new Texture2D(plan.cols, plan.rows, TextureFormat.Alpha8, false, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "WH Classes"
        };
        byte[] raw = new byte[plan.cols * plan.rows];
        for (int r = 0; r < plan.rows; r++)
        {
            for (int c = 0; c < plan.cols; c++) raw[(plan.rows - 1 - r) * plan.cols + c] = plan.LightClasses[r * plan.cols + c];
        }
        _classTex.LoadRawTextureData(raw);
        _classTex.Apply(false, true);
        _ambientDirty = true;
    }

    public LodgeLight AddLight(Vector2 world, float radiusPx, Color color, float intensity, int flicker, byte cls, bool cone)
    {
        LodgeLight l = new LodgeLight
        {
            World = world,
            RadiusPx = radiusPx,
            Color = color,
            Intensity = intensity,
            Flicker = flicker,
            Class = cls,
            Cone = cone,
            Seed = _lights.Count * 1.731f
        };
        _lights.Add(l);
        return l;
    }

    public void RemoveLight(LodgeLight light)
    {
        _lights.Remove(light);
    }

    public void SetMood(LightMood mood, float seconds)
    {
        _moodFrom = _mood;
        _moodTo = mood;
        _moodSeconds = Mathf.Max(0.01f, seconds);
        _moodT = 0f;
    }

    public void SetRoomVisible(int roomIndex, bool visible, bool instant)
    {
        int k = roomIndex + 1;
        if (k < 1 || k > GameConfig.MaxRooms) return;
        _revealTarget[k] = visible ? 1f : 0f;
        if (instant && _reveal[k] != _revealTarget[k])
        {
            _reveal[k] = _revealTarget[k];
            _ambientDirty = true;
        }
    }

    /// <summary>夜晚待在房內時，門外走廊與公區壓暗，只剩黑影輪廓。</summary>
    public void SetOutsideDim(bool dim, bool instant)
    {
        _outsideDimTarget = dim ? 1f : 0f;
        if (instant)
        {
            _outsideDim = _outsideDimTarget;
            _ambientDirty = true;
        }
    }

    public void SetGhostView(bool on) { _ghostTarget = on ? 1f : 0f; }
    /// <summary>0..1，附近有立即危險（破門、倒數）時的紅色暈影。</summary>
    public void SetDanger(float amount) { _danger = Mathf.Clamp01(amount); }

    // ---------- 每幀 ----------

    private void Update()
    {
        float dt = Time.deltaTime;
        if (_moodT < 1f)
        {
            _moodT = Mathf.Min(1f, _moodT + dt / _moodSeconds);
            _mood = LightMood.Lerp(_moodFrom, _moodTo, Mathf.SmoothStep(0f, 1f, _moodT));
            _ambientDirty = true;
        }
        for (int i = 1; i <= GameConfig.MaxRooms; i++)
        {
            if (_reveal[i] == _revealTarget[i]) continue;
            _reveal[i] = Mathf.MoveTowards(_reveal[i], _revealTarget[i], dt / RevealSeconds);
            _ambientDirty = true;
        }
        if (_outsideDim != _outsideDimTarget)
        {
            _outsideDim = Mathf.MoveTowards(_outsideDim, _outsideDimTarget, dt / RevealSeconds);
            _ambientDirty = true;
        }
        _ghost = Mathf.MoveTowards(_ghost, _ghostTarget, dt / 0.8f);
    }

    private void RebuildAmbient()
    {
        _ambientDirty = false;
        Color outside = new Color(0.215f, 0.20f, 0.335f);
        for (int k = 0; k < LodgePlan.ClassCount; k++)
        {
            Color c;
            float a = 1f;
            if (k == LodgePlan.ClassNone) c = _mood.Cap;
            else if (k == LodgePlan.ClassOutdoors) c = _mood.Outdoors;
            else if (k == LodgePlan.ClassPublic)
            {
                c = Color.Lerp(_mood.Public, outside, _outsideDim);
                a = Mathf.Lerp(1f, 0.42f, _outsideDim);
            }
            else if (k == LodgePlan.ClassDoorway)
            {
                c = Color.Lerp(_mood.Public, outside, _outsideDim) * 0.8f;
                a = Mathf.Lerp(0.75f, 0.42f, _outsideDim);
            }
            else
            {
                float e = Mathf.SmoothStep(0f, 1f, _reveal[k]);
                c = Color.Lerp(Memory, _mood.Room, e);
                a = e;
            }
            _palette[k] = new Color32(To8(c.r / 1.5f), To8(c.g / 1.5f), To8(c.b / 1.5f), To8(a));
        }
        int cols = _plan.cols, rows = _plan.rows;
        byte[] cls = _plan.LightClasses;
        for (int r = 0; r < rows; r++)
        {
            int src = r * cols, dst = (rows - 1 - r) * cols;
            for (int c = 0; c < cols; c++) _ambientPixels[dst + c] = _palette[cls[src + c]];
        }
        _ambientTex.SetPixels32(_ambientPixels);
        _ambientTex.Apply(false);
    }

    private static byte To8(float v)
    {
        return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }

    private void OnPreCull()
    {
        if (_plan == null) return;
        if (_ambientDirty) RebuildAmbient();

        float artH = _cam.orthographicSize * 2f * WhArt.Ppu;
        float artW = artH * _cam.aspect;
        Vector2 center = _plan.ToMapPx(transform.position);
        _viewPx = new Rect(center.x - artW * 0.5f, center.y - artH * 0.5f, artW, artH);

        int x0 = Mathf.FloorToInt(_viewPx.xMin) - 1, y0 = Mathf.FloorToInt(_viewPx.yMin) - 1;
        int w = Mathf.CeilToInt(artW) + 3, h = Mathf.CeilToInt(artH) + 3;
        _rtPx = new RectInt(x0, y0, w, h);
        if (_lightRt == null || _lightRt.width != w || _lightRt.height != h)
        {
            if (_lightRt != null) _lightRt.Release();
            _lightRt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "WH Light Map"
            };
        }

        BuildQuad();
        BuildLightMesh();

        _mat.SetTexture("_AmbientTex", _ambientTex);
        _mat.SetTexture("_ClassTex", _classTex);
        _mat.SetTexture("_LightTex", _lightRt);
        _mat.SetVector("_GridPx", new Vector4(_plan.WidthPx, _plan.HeightPx, 0f, 0f));
        _mat.SetVector("_RtRect", new Vector4(x0, y0, w, h));

        _cb.Clear();
        _cb.SetRenderTarget(_lightRt);
        _cb.ClearRenderTarget(false, true, Color.black);
        _cb.DrawMesh(_quad, Matrix4x4.identity, _mat, 0, 0);
        if (_verts.Count > 0) _cb.DrawMesh(_lightMesh, Matrix4x4.identity, _mat, 0, 1);
        Graphics.ExecuteCommandBuffer(_cb);
    }

    private void BuildQuad()
    {
        float x0 = _rtPx.x, y0 = _rtPx.y, x1 = x0 + _rtPx.width, y1 = y0 + _rtPx.height;
        _quad.Clear();
        _quad.vertices = new[] { new Vector3(x0, y0), new Vector3(x0, y1), new Vector3(x1, y1), new Vector3(x1, y0) };
        _quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        _quad.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
    }

    private void BuildLightMesh()
    {
        _verts.Clear();
        _cols.Clear();
        _uvs.Clear();
        _uv2s.Clear();
        _tris.Clear();

        for (int i = 0; i < _lights.Count; i++)
        {
            LodgeLight l = _lights[i];
            if (!l.Enabled || l.Fade <= 0.001f) continue;
            Vector2 p = _plan.ToMapPx(l.World);
            float r = l.RadiusPx;
            if (p.x + r < _rtPx.xMin || p.x - r > _rtPx.xMax || p.y + r < _rtPx.yMin || p.y - r > _rtPx.yMax) continue;

            float power = l.Intensity * l.Fade * _mood.LightPower * Flicker(l);
            Color c = new Color(l.Color.r * power, l.Color.g * power, l.Color.b * power, 1f);
            float kind = l.Cone ? 1f : 0f;
            int b = _verts.Count;
            if (l.Cone)
            {
                // 錐形光：由頂點向下展開；uv.y 0 = 光源、1 = 末端
                float hw = r * 0.4f;
                _verts.Add(new Vector3(p.x - hw, p.y - r)); _uvs.Add(new Vector2(-1f, 1f));
                _verts.Add(new Vector3(p.x - hw, p.y)); _uvs.Add(new Vector2(-1f, 0f));
                _verts.Add(new Vector3(p.x + hw, p.y)); _uvs.Add(new Vector2(1f, 0f));
                _verts.Add(new Vector3(p.x + hw, p.y - r)); _uvs.Add(new Vector2(1f, 1f));
            }
            else
            {
                _verts.Add(new Vector3(p.x - r, p.y - r)); _uvs.Add(new Vector2(-1f, -1f));
                _verts.Add(new Vector3(p.x - r, p.y + r)); _uvs.Add(new Vector2(-1f, 1f));
                _verts.Add(new Vector3(p.x + r, p.y + r)); _uvs.Add(new Vector2(1f, 1f));
                _verts.Add(new Vector3(p.x + r, p.y - r)); _uvs.Add(new Vector2(1f, -1f));
            }
            for (int k = 0; k < 4; k++)
            {
                _cols.Add(c);
                _uv2s.Add(new Vector2(l.Class, kind));
            }
            _tris.Add(b); _tris.Add(b + 1); _tris.Add(b + 2);
            _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 3);
        }

        _lightMesh.Clear();
        if (_verts.Count == 0) return;
        _lightMesh.SetVertices(_verts);
        _lightMesh.SetColors(_cols);
        _lightMesh.SetUVs(0, _uvs);
        _lightMesh.SetUVs(1, _uv2s);
        _lightMesh.SetTriangles(_tris, 0, false);
        _lightMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
    }

    private static float Flicker(LodgeLight l)
    {
        float t = Time.time;
        switch (l.Flicker)
        {
            case 1: // 火焰：約 11 fps 的小幅跳動
                return 0.86f + 0.16f * Mathf.PerlinNoise(Mathf.Floor(t * 11f) * 0.37f, l.Seed);
            case 2: // 檯燈：緩慢呼吸，偶爾輕閃
                float n = Mathf.PerlinNoise(Mathf.Floor(t * 7f) * 0.21f, l.Seed + 9f);
                return n > 0.86f ? 0.9f : 0.97f + 0.03f * Mathf.Sin(t * 1.3f + l.Seed);
            case 3: // 螢幕／水光
                return 0.93f + 0.07f * Mathf.Sin(t * 2.6f + l.Seed);
            default:
                return 1f;
        }
    }

    private void OnRenderImage(RenderTexture src, RenderTexture dst)
    {
        if (_plan == null)
        {
            Graphics.Blit(src, dst);
            return;
        }
        Color grade = _mood.Grade;
        grade = Color.Lerp(grade, new Color(0.80f, 0.90f, 1.06f, 0.38f), _ghost);
        _mat.SetVector("_ViewRect", new Vector4(_viewPx.x, _viewPx.y, _viewPx.width, _viewPx.height));
        _mat.SetVector("_Grade", new Vector4(grade.r, grade.g, grade.b, grade.a));
        _mat.SetVector("_Snow", new Vector4(_mood.Snow, _mood.Wind, _mood.Mist, Time.time));
        float pulse = _danger * (0.75f + 0.25f * Mathf.Sin(Time.time * 6.5f));
        _mat.SetVector("_Vignette", new Vector4(Mathf.Lerp(_mood.Vignette, 0.85f, pulse), Mathf.Lerp(0.78f, 0.62f, pulse), 0.62f, 0f));
        _mat.SetColor("_VignetteColor", Color.Lerp(new Color(0.055f, 0.04f, 0.10f), new Color(0.42f, 0.04f, 0.08f), pulse));
        Graphics.Blit(src, dst, _mat, 2);
    }

    /// <summary>各階段的光照基調。</summary>
    public static class Moods
    {
        public static readonly LightMood Night = new LightMood
        {
            Cap = new Color(0.16f, 0.14f, 0.24f),
            Outdoors = new Color(0.30f, 0.36f, 0.62f),
            Room = new Color(0.52f, 0.45f, 0.54f),
            Public = new Color(0.42f, 0.38f, 0.52f),
            LightPower = 1f,
            Grade = new Color(1.0f, 0.985f, 1.03f, 1.04f),
            Vignette = 0.62f,
            Snow = 0.95f,
            Wind = 1.5f,
            Mist = 0.55f
        };

        public static readonly LightMood Day = new LightMood
        {
            Cap = new Color(0.62f, 0.58f, 0.66f),
            Outdoors = new Color(0.95f, 0.97f, 1.02f),
            Room = new Color(0.86f, 0.81f, 0.80f),
            Public = new Color(0.88f, 0.84f, 0.84f),
            LightPower = 0.36f,
            Grade = new Color(1.02f, 1.0f, 0.985f, 1.04f),
            Vignette = 0.30f,
            Snow = 0.42f,
            Wind = 0.7f,
            Mist = 0.28f
        };

        public static readonly LightMood Dusk = new LightMood
        {
            Cap = new Color(0.34f, 0.27f, 0.36f),
            Outdoors = new Color(0.58f, 0.50f, 0.66f),
            Room = new Color(0.60f, 0.50f, 0.54f),
            Public = new Color(0.66f, 0.55f, 0.56f),
            LightPower = 0.82f,
            Grade = new Color(1.05f, 0.99f, 0.93f, 1.05f),
            Vignette = 0.46f,
            Snow = 0.60f,
            Wind = 1.0f,
            Mist = 0.36f
        };

        public static readonly LightMood Verdict = new LightMood
        {
            Cap = new Color(0.24f, 0.18f, 0.28f),
            Outdoors = new Color(0.42f, 0.40f, 0.62f),
            Room = new Color(0.46f, 0.36f, 0.44f),
            Public = new Color(0.50f, 0.39f, 0.46f),
            LightPower = 0.95f,
            Grade = new Color(1.06f, 0.96f, 0.95f, 1.0f),
            Vignette = 0.62f,
            Snow = 0.80f,
            Wind = 1.3f,
            Mist = 0.45f
        };
    }
}
