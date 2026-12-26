using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>一段逐幀動畫（每幀可有不同停留時間）。</summary>
public sealed class SpriteClip
{
    public readonly string Name;
    public readonly bool Loop;
    public readonly Sprite[] Frames;
    public readonly float Length;
    private readonly float[] _ends;

    public SpriteClip(string name, bool loop, Sprite[] frames, int[] milliseconds)
    {
        Name = name;
        Loop = loop;
        Frames = frames;
        _ends = new float[frames.Length];
        float t = 0f;
        for (int i = 0; i < frames.Length; i++)
        {
            t += Mathf.Max(1, milliseconds[Mathf.Min(i, milliseconds.Length - 1)]) / 1000f;
            _ends[i] = t;
        }
        Length = t;
    }

    public int IndexAt(float time)
    {
        if (Frames.Length <= 1) return 0;
        if (Loop) time = Mathf.Repeat(time, Length);
        for (int i = 0; i < _ends.Length; i++)
        {
            if (time < _ends[i]) return i;
        }
        return _ends.Length - 1;
    }

    public Sprite At(float time)
    {
        return Frames[IndexAt(time)];
    }
}

/// <summary>一張角色動畫表（所有畫格同尺寸、同 Pivot），由 tools/art 輸出的 *_clips.json 描述。</summary>
public sealed class ClipSheet
{
    [Serializable]
    private class ClipDef
    {
        public string name;
        public bool loop;
        public int[] f;
        public int[] ms;
    }

    [Serializable]
    private class SheetDef
    {
        public string name;
        public int fw, fh, px, py, count;
        public ClipDef[] clips;
    }

    public readonly int FrameWidth;
    public readonly int FrameHeight;
    public readonly Vector2Int PivotPx;
    private readonly Dictionary<string, SpriteClip> _clips = new Dictionary<string, SpriteClip>();

    public ClipSheet(string json, IDictionary<string, Sprite> frames)
    {
        SheetDef def = JsonUtility.FromJson<SheetDef>(json);
        FrameWidth = def.fw;
        FrameHeight = def.fh;
        PivotPx = new Vector2Int(def.px, def.py);
        foreach (ClipDef c in def.clips)
        {
            Sprite[] sprites = new Sprite[c.f.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                frames.TryGetValue(def.name + "_" + c.f[i].ToString("000"), out sprites[i]);
            }
            _clips[c.name] = new SpriteClip(c.name, c.loop, sprites, c.ms);
        }
    }

    public bool Has(string clip)
    {
        return _clips.ContainsKey(clip);
    }

    public SpriteClip Get(string clip)
    {
        SpriteClip c;
        return clip != null && _clips.TryGetValue(clip, out c) ? c : null;
    }
}
