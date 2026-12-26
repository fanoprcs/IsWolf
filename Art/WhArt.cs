using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 美術資源唯一入口：圖集、角色動畫表、背景、地圖資料、音效、字型與 Shader。
/// 所有素材放在 Resources/WH/，由 tools/art 管線輸出、WhArtImporter 統一匯入規格。
/// 載入結果會快取，離開地圖時不需要逐一釋放。
/// </summary>
public static class WhArt
{
    /// <summary>全遊戲共同像素密度：29 個美術像素 = 1 Unity 單位（一塊地磚 24 px）。</summary>
    public const float Ppu = 29f;
    public const int SkinCount = 9;

    private static readonly Dictionary<string, Dictionary<string, Sprite>> Atlases = new Dictionary<string, Dictionary<string, Sprite>>();
    private static readonly Dictionary<string, Sprite[]> FrameCache = new Dictionary<string, Sprite[]>();
    private static readonly Dictionary<string, ClipSheet> Sheets = new Dictionary<string, ClipSheet>();
    private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
    private static readonly Dictionary<string, Shader> Shaders = new Dictionary<string, Shader>();
    private static Font _font;
    private static Material _spriteMaterial;
    private static Material _actorMaterial;

    private static Dictionary<string, Sprite> Atlas(string path)
    {
        Dictionary<string, Sprite> map;
        if (Atlases.TryGetValue(path, out map)) return map;
        map = new Dictionary<string, Sprite>();
        foreach (Sprite s in Resources.LoadAll<Sprite>("WH/" + path)) map[s.name] = s;
        if (map.Count == 0) Debug.LogError("[WhArt] 找不到圖集：" + path);
        Atlases[path] = map;
        return map;
    }

    public static Sprite Get(string atlas, string name)
    {
        Sprite s;
        if (Atlas("Sprites/" + atlas).TryGetValue(name, out s)) return s;
        Debug.LogWarning("[WhArt] 圖集 " + atlas + " 缺少圖格：" + name);
        return null;
    }

    public static bool Has(string atlas, string name)
    {
        return Atlas("Sprites/" + atlas).ContainsKey(name);
    }

    public static Sprite Ui(string name) { return Get("ui", name); }
    public static Sprite Icon(string name) { return Get("icons", "ic_" + name); }
    public static Sprite Fx(string name) { return Get("fx", name); }
    public static Sprite Bust(int skin) { return Get("portraits", "bust_" + ClampSkin(skin)); }
    public static Sprite Head(int skin) { return Get("portraits", "head_" + ClampSkin(skin)); }

    public static Sprite RoleEmblem(Careers career, bool leader)
    {
        switch (career)
        {
            case Careers.wolf: return Get("icons", leader ? "role_leader" : "role_wolf");
            case Careers.hunter: return Get("icons", "role_hunter");
            case Careers.doctor: return Get("icons", "role_doctor");
            case Careers.engineer: return Get("icons", "role_engineer");
            default: return Get("icons", "role_human");
        }
    }

    public static int ClampSkin(int skin)
    {
        return Mathf.Clamp(skin, 1, SkinCount);
    }

    /// <summary>取得 name_0、name_1… 連號畫格；沒有連號時回傳單格。</summary>
    public static Sprite[] Frames(string atlas, string name)
    {
        string key = atlas + "/" + name;
        Sprite[] arr;
        if (FrameCache.TryGetValue(key, out arr)) return arr;
        Dictionary<string, Sprite> map = Atlas("Sprites/" + atlas);
        List<Sprite> list = new List<Sprite>();
        Sprite s;
        while (map.TryGetValue(name + "_" + list.Count, out s)) list.Add(s);
        if (list.Count == 0 && map.TryGetValue(name, out s)) list.Add(s);
        if (list.Count == 0) Debug.LogWarning("[WhArt] 圖集 " + atlas + " 缺少動畫：" + name);
        arr = list.ToArray();
        FrameCache[key] = arr;
        return arr;
    }

    public static ClipSheet Character(int skin)
    {
        return Sheet("char_" + ClampSkin(skin));
    }

    public static ClipSheet Wolf(int skin)
    {
        return Sheet("wolf_" + ClampSkin(skin));
    }

    private static ClipSheet Sheet(string name)
    {
        ClipSheet sheet;
        if (Sheets.TryGetValue(name, out sheet)) return sheet;
        TextAsset json = Resources.Load<TextAsset>("WH/Characters/" + name + "_clips");
        sheet = new ClipSheet(json.text, Atlas("Characters/" + name));
        Sheets[name] = sheet;
        return sheet;
    }

    public static Sprite Background(string name)
    {
        return Resources.Load<Sprite>("WH/Backgrounds/" + name);
    }

    public static T Data<T>(string path)
    {
        TextAsset json = Resources.Load<TextAsset>("WH/" + path);
        return JsonUtility.FromJson<T>(json.text);
    }

    public static AudioClip Sound(string name)
    {
        AudioClip c;
        if (Clips.TryGetValue(name, out c)) return c;
        c = Resources.Load<AudioClip>("WH/Audio/" + name);
        if (c == null) Debug.LogWarning("[WhArt] 缺少音效：" + name);
        Clips[name] = c;
        return c;
    }

    public static Shader LoadShader(string file)
    {
        Shader s;
        if (Shaders.TryGetValue(file, out s) && s != null) return s;
        s = Resources.Load<Shader>("WH/Shaders/" + file);
        Shaders[file] = s;
        return s;
    }

    /// <summary>角色與特效共用材質（支援閃白／剪影／溶解，參數以 MaterialPropertyBlock 個別設定）。</summary>
    public static Material SpriteMaterial
    {
        get
        {
            if (_spriteMaterial == null) _spriteMaterial = new Material(LoadShader("WhSprite")) { name = "WH Sprite" };
            return _spriteMaterial;
        }
    }

    /// <summary>角色本體材質：額外記錄離地高度，讓整個人物依「腳下」的光線受光，不會被背後的牆面切成兩截。</summary>
    public static Material ActorMaterial
    {
        get
        {
            if (_actorMaterial == null) _actorMaterial = new Material(LoadShader("WhActor")) { name = "WH Actor" };
            return _actorMaterial;
        }
    }

    /// <summary>全遊戲唯一字型：俐方體 11 號（原生 12 px，僅以 12 的整數倍使用）。</summary>
    public static Font PixelFont
    {
        get
        {
            if (_font == null)
            {
                _font = Resources.Load<Font>("WH/Fonts/pixel_font");
                if (_font == null)
                {
                    Debug.LogError("[WhArt] 找不到像素字型");
                    _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                KeepSharp(_font);
                Font.textureRebuilt += KeepSharp;
            }
            return _font;
        }
    }

    private static void KeepSharp(Font f)
    {
        if (f != null && f.material != null && f.material.mainTexture != null) f.material.mainTexture.filterMode = FilterMode.Point;
    }
}
