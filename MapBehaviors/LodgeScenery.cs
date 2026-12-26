using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 山莊場景道具的集中更新器：
/// - 所有環境動畫（火焰、燭光、水族箱、樹梢、旗幟、窗景…）共用一個 Update，只在換格且位於畫面內時更新貼圖。
/// - 高大的家具擋住本地玩家時會淡化，避免角色完全消失在家具後方（其他玩家不受影響，不洩漏任何人的位置）。
/// </summary>
public class LodgeScenery : MonoBehaviour
{
    private sealed class Animated
    {
        public SpriteRenderer Renderer;
        public Sprite[] Frames;
        public float FrameSeconds;
        public float Offset;
        public int Last = -1;
    }

    private sealed class Occluder
    {
        public SpriteRenderer Renderer;
        public Rect Area;       // 世界座標：玩家腳點落在此範圍 = 被擋住
        public float Alpha = 1f;
    }

    private const string NightWindow = "win_night_";
    private const string DayWindow = "win_day_";

    private readonly List<Animated> _animated = new List<Animated>();
    private readonly List<Occluder> _occluders = new List<Occluder>();
    private readonly List<KeyValuePair<Animated, string>> _windows = new List<KeyValuePair<Animated, string>>();
    private Dictionary<string, PropDefs.Def> _defs;

    private PropDefs.Def Def(string prop)
    {
        if (_defs == null)
        {
            _defs = new Dictionary<string, PropDefs.Def>();
            foreach (PropDefs.Def d in WhArt.Data<PropDefs>("Data/props_defs").items) _defs[d.n] = d;
        }
        PropDefs.Def def;
        return _defs.TryGetValue(prop, out def) ? def : null;
    }

    /// <summary>建立一件道具；wall = 掛在牆面（永遠在角色後方），否則以底線做 Y 排序。</summary>
    public SpriteRenderer Add(Transform parent, string prop, Vector3 position, bool flip, bool wall)
    {
        Sprite[] frames = WhArt.Frames("props", prop);
        if (frames.Length == 0) return null;

        GameObject go = new GameObject(prop);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = frames[0];
        sr.flipX = flip;
        if (wall)
        {
            sr.sortingLayerName = "Ground";
            sr.sortingOrder = 3;
        }
        else
        {
            sr.sortingLayerName = "Object";
            sr.sortingOrder = CharacterView.SortOrder(position.y);
        }

        if (frames.Length > 1)
        {
            PropDefs.Def def = Def(prop);
            Animated anim = new Animated
            {
                Renderer = sr,
                Frames = frames,
                FrameSeconds = (def != null && def.ms > 0f ? def.ms : 180f) / 1000f,
                Offset = Mathf.Repeat(position.x * 0.71f + position.y * 1.37f, 1f) * frames.Length
            };
            _animated.Add(anim);
            if (prop.StartsWith(NightWindow, System.StringComparison.Ordinal))
            {
                _windows.Add(new KeyValuePair<Animated, string>(anim, prop.Substring(NightWindow.Length)));
            }
        }

        if (!wall && frames[0].rect.height >= 44f)
        {
            Vector2 size = frames[0].rect.size / WhArt.Ppu;
            _occluders.Add(new Occluder
            {
                Renderer = sr,
                Area = new Rect(position.x - size.x * 0.5f, position.y + 4f / WhArt.Ppu, size.x, size.y - 22f / WhArt.Ppu)
            });
        }
        return sr;
    }

    /// <summary>窗景與日夜同步（夜晚是月光風雪、白天是雪地晨光）。</summary>
    public void SetNightWindows(bool night)
    {
        foreach (KeyValuePair<Animated, string> pair in _windows)
        {
            Sprite[] frames = WhArt.Frames("props", (night ? NightWindow : DayWindow) + pair.Value);
            if (frames.Length == 0) continue;
            pair.Key.Frames = frames;
            pair.Key.Last = -1;
        }
    }

    private void Update()
    {
        float t = Time.time;
        for (int i = 0; i < _animated.Count; i++)
        {
            Animated a = _animated[i];
            if (!a.Renderer.isVisible) continue;
            int frame = Mathf.FloorToInt(t / a.FrameSeconds + a.Offset) % a.Frames.Length;
            if (frame == a.Last) continue;
            a.Last = frame;
            a.Renderer.sprite = a.Frames[frame];
        }

        Transform focus = CameraFollow2D.Instance != null ? CameraFollow2D.Instance.target : null;
        if (focus == null) return;
        Vector2 p = focus.position;
        float step = Time.deltaTime / 0.18f;
        for (int i = 0; i < _occluders.Count; i++)
        {
            Occluder o = _occluders[i];
            float target = o.Area.Contains(p) ? 0.45f : 1f;
            if (Mathf.Approximately(o.Alpha, target)) continue;
            o.Alpha = Mathf.MoveTowards(o.Alpha, target, step);
            o.Renderer.color = new Color(1f, 1f, 1f, o.Alpha);
        }
    }
}
