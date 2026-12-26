using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 場景特效池：逐幀特效、碎屑、腳印、槍線與短暫光源，全部以像素圖格呈現並重複使用物件。
/// 呼叫端必須先確認該特效的來源對本地玩家可見（例如隱藏房間裡的人不會留下任何可見的塵土）。
/// </summary>
public class WorldFx : MonoBehaviour
{
    private const int MaxParticles = 160;

    private sealed class Item
    {
        public Transform T;
        public SpriteRenderer R;
        public Sprite[] Frames;
        public float FrameSeconds;
        public float Life;
        public float Age;
        public Vector3 Velocity;
        public float Gravity;
        public float FloorY;
        public Transform Follow;
        public Vector3 FollowOffset;
        public int SortBias;
        public bool Ysort;
        public float FadeFrom = 1f;   // 剩餘比例低於此值開始淡出
        public float Alpha = 1f;
        public bool Active;
    }

    private sealed class TimedLight
    {
        public LodgeLight Light;
        public float Life;
        public float Age;
    }

    private static WorldFx _instance;
    private readonly List<Item> _items = new List<Item>();
    private readonly List<TimedLight> _lights = new List<TimedLight>();
    private int _cursor;

    private static WorldFx Instance
    {
        get
        {
            if (_instance == null) _instance = new GameObject("WorldFx").AddComponent<WorldFx>();
            return _instance;
        }
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private Item Rent()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            _cursor = (_cursor + 1) % _items.Count;
            if (!_items[_cursor].Active) return Reset(_items[_cursor]);
        }
        if (_items.Count >= MaxParticles)
        {
            _cursor = (_cursor + 1) % _items.Count;
            return Reset(_items[_cursor]);
        }
        GameObject go = new GameObject("Fx");
        go.transform.SetParent(transform, false);
        Item item = new Item { T = go.transform, R = go.AddComponent<SpriteRenderer>() };
        item.R.sharedMaterial = WhArt.SpriteMaterial;
        _items.Add(item);
        return Reset(item);
    }

    private static Item Reset(Item item)
    {
        item.Active = true;
        item.Age = 0f;
        item.Velocity = Vector3.zero;
        item.Gravity = 0f;
        item.FloorY = float.MinValue;
        item.Follow = null;
        item.FadeFrom = 0f;
        item.Alpha = 1f;
        item.SortBias = 0;
        item.Ysort = true;
        item.R.enabled = true;
        item.R.flipX = false;
        item.R.color = Color.white;
        item.R.sortingLayerName = "Object";
        item.T.localRotation = Quaternion.identity;
        return item;
    }

    /// <summary>播放一次逐幀特效。sortBias 為像素，越大越靠前。</summary>
    public static void Play(string anim, Vector3 pos, float frameSeconds, int sortBias = 0, bool flip = false, Transform follow = null)
    {
        Sprite[] frames = WhArt.Frames("fx", anim);
        if (frames.Length == 0) return;
        Item it = Instance.Rent();
        it.Frames = frames;
        it.FrameSeconds = frameSeconds;
        it.Life = frames.Length * frameSeconds;
        it.T.position = pos;
        it.Follow = follow;
        it.FollowOffset = follow != null ? pos - follow.position : Vector3.zero;
        it.SortBias = sortBias;
        it.R.flipX = flip;
        it.R.sprite = frames[0];
        it.R.sortingOrder = CharacterView.SortOrder(pos.y) + sortBias;
    }

    /// <summary>向外噴散的碎屑（木片、火星、血滴），落地後停住並淡出。</summary>
    public static void Burst(Vector3 pos, string anim, int count, float speed, float life, float gravity = 9f)
    {
        Sprite[] frames = WhArt.Frames("fx", anim);
        if (frames.Length == 0) return;
        for (int i = 0; i < count; i++)
        {
            Item it = Instance.Rent();
            it.Frames = new[] { frames[Random.Range(0, frames.Length)] };
            it.FrameSeconds = 1f;
            it.Life = life * Random.Range(0.75f, 1.35f);
            it.T.position = pos + new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(-0.1f, 0.2f), 0f);
            float a = Random.Range(0.12f, 0.88f) * Mathf.PI;
            it.Velocity = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * speed * Random.Range(0.5f, 1.1f);
            it.Gravity = gravity;
            it.FloorY = pos.y - Random.Range(0.35f, 0.9f);
            it.FadeFrom = 0.35f;
            it.SortBias = 24;
            it.R.flipX = Random.value > 0.5f;
        }
    }

    /// <summary>貼在地面上的殘留物（腳印、血灘），數秒後淡出。</summary>
    public static void Decal(string sprite, Vector3 pos, float life, float alpha = 1f, bool flip = false)
    {
        Item it = Instance.Rent();
        it.Frames = new[] { WhArt.Fx(sprite) };
        it.FrameSeconds = 1f;
        it.Life = life;
        it.T.position = pos;
        it.FadeFrom = 0.45f;
        it.Alpha = alpha;
        it.Ysort = false;
        it.R.flipX = flip;
        it.R.color = new Color(1f, 1f, 1f, alpha);
        it.R.sortingLayerName = "Ground";
        it.R.sortingOrder = 5;
        it.R.sprite = it.Frames[0];
    }

    /// <summary>緩慢飄升的單格粒子（爐火火星、光塵）。</summary>
    public static void Drift(string sprite, Vector3 pos, Vector3 velocity, float life, float alpha)
    {
        Item it = Instance.Rent();
        it.Frames = new[] { WhArt.Fx(sprite) };
        it.FrameSeconds = 1f;
        it.Life = life;
        it.T.position = pos;
        it.Velocity = velocity;
        it.FadeFrom = 0.6f;
        it.Alpha = alpha;
        it.SortBias = 40;
        it.R.sprite = it.Frames[0];
    }

    /// <summary>獵槍彈道：一排逐漸消散的像素光點。</summary>
    public static void Tracer(Vector3 from, Vector3 to)
    {
        float dist = Vector2.Distance(from, to);
        int n = Mathf.Clamp(Mathf.RoundToInt(dist * 7f), 2, 26);
        for (int i = 1; i <= n; i++)
        {
            Item it = Instance.Rent();
            it.Frames = new[] { WhArt.Fx("ember") };
            it.FrameSeconds = 1f;
            it.Life = 0.10f + 0.22f * i / n;
            it.T.position = Vector3.Lerp(from, to, (float)i / n);
            it.Velocity = new Vector3(0f, 0.18f, 0f);
            it.FadeFrom = 0.7f;
            it.SortBias = 60;
        }
    }

    /// <summary>短暫的加算光（槍口火光、撞擊閃光）。</summary>
    public static void Glow(Vector3 pos, float radiusPx, Color color, float intensity, float seconds)
    {
        LodgeLighting lighting = LodgeLighting.Instance;
        if (lighting == null) return;
        LodgeLight l = lighting.AddLight(pos, radiusPx, color, intensity, 0, 0, false);
        Instance._lights.Add(new TimedLight { Light = l, Life = seconds });
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        for (int i = 0; i < _items.Count; i++)
        {
            Item it = _items[i];
            if (!it.Active) continue;
            it.Age += dt;
            if (it.Age >= it.Life)
            {
                it.Active = false;
                it.R.enabled = false;
                continue;
            }
            if (it.Follow != null) it.T.position = it.Follow.position + it.FollowOffset;
            if (it.Velocity != Vector3.zero)
            {
                it.Velocity.y -= it.Gravity * dt;
                Vector3 p = it.T.position + it.Velocity * dt;
                if (p.y < it.FloorY)
                {
                    p.y = it.FloorY;
                    it.Velocity = Vector3.zero;
                }
                it.T.position = p;
            }
            int f = Mathf.Min(it.Frames.Length - 1, Mathf.FloorToInt(it.Age / it.FrameSeconds));
            it.R.sprite = it.Frames[f];
            float left = 1f - it.Age / it.Life;
            if (it.FadeFrom > 0f)
            {
                // 以 4 階透明度淡出，維持像素風格的離散變化
                float a = left >= it.FadeFrom ? 1f : Mathf.Ceil(left / it.FadeFrom * 4f) / 4f;
                it.R.color = new Color(1f, 1f, 1f, a * it.Alpha);
            }
            if (it.Ysort) it.R.sortingOrder = CharacterView.SortOrder(it.T.position.y) + it.SortBias;
        }

        LodgeLighting lighting = LodgeLighting.Instance;
        for (int i = _lights.Count - 1; i >= 0; i--)
        {
            TimedLight l = _lights[i];
            l.Age += dt;
            if (l.Age >= l.Life)
            {
                if (lighting != null) lighting.RemoveLight(l.Light);
                _lights.RemoveAt(i);
                continue;
            }
            l.Light.Fade = 1f - l.Age / l.Life;
        }
    }
}
