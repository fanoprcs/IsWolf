using UnityEngine;

/// <summary>
/// 山莊氛圍總管：依階段切換光照基調與窗景，並負責環境音（風雪、爐火）、爐火火星與白天光塵。
/// 所有粒子都是單格像素圖，數量固定且只在鏡頭附近生成，不影響判讀與效能。
/// </summary>
public class LodgeAtmosphere : MonoBehaviour
{
    private GameManager _gm;
    private AudioSource _wind;
    private AudioSource _fire;
    private float _emberTimer;
    private float _moteTimer;
    private bool _night = true;

    private void Awake()
    {
        _wind = NewLoop("amb_wind");
        _fire = NewLoop("amb_fire");
    }

    private AudioSource NewLoop(string clip)
    {
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.clip = WhArt.Sound(clip);
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.volume = 0f;
        return src;
    }

    public void SetPhase(GamePhase phase, bool instant = false)
    {
        LodgeLighting lighting = LodgeLighting.Instance;
        _night = phase == GamePhase.night;
        if (lighting != null)
        {
            lighting.SetMood(MoodFor(phase), instant ? 0.01f : 1.2f);
            GameManager gm = GameManager.Instance;
            lighting.SetGhostView(gm != null && !gm.isPlayerAlive && phase != GamePhase.gameOver);
        }
        if (GameManager.Instance != null && GameManager.Instance.MapBuilder != null) GameManager.Instance.MapBuilder.SetNight(_night);
    }

    private static LightMood MoodFor(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.day: return LodgeLighting.Moods.Day;
            case GamePhase.discussion: return LodgeLighting.Moods.Dusk;
            case GamePhase.vote:
            case GamePhase.lastWords: return LodgeLighting.Moods.Verdict;
            default: return LodgeLighting.Moods.Night;
        }
    }

    private void Update()
    {
        if (_gm == null) _gm = GameManager.Instance;
        if (_gm == null || !_gm.gameStart || _gm.MapBuilder == null || !_gm.MapBuilder.IsBuilt)
        {
            Fade(_wind, 0f);
            Fade(_fire, 0f);
            return;
        }
        CameraFollow2D cam = CameraFollow2D.Instance;
        Transform ear = cam != null ? cam.target : null;
        if (ear == null) return;

        float sfx = MusicPlayer.Instance != null ? MusicPlayer.Instance.SfxVolume : 0.85f;
        bool outside = _gm.MapBuilder.Plan.IsOutdoors(ear.position);
        float gust = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 0.23f, 3.1f);
        Fade(_wind, (outside ? 0.55f : 0.13f) * gust * sfx);

        float nearest = float.MaxValue;
        foreach (Vector3 p in _gm.MapBuilder.FirePoints) nearest = Mathf.Min(nearest, Vector2.Distance(p, ear.position));
        Fade(_fire, Mathf.Clamp01(1f - nearest / 6.5f) * 0.42f * sfx);

        SpawnEmbers();
        SpawnMotes(cam);
    }

    private static void Fade(AudioSource src, float target)
    {
        src.volume = Mathf.MoveTowards(src.volume, target, Time.deltaTime * 0.7f);
        if (src.volume > 0.001f && !src.isPlaying) src.Play();
        else if (src.volume <= 0.001f && src.isPlaying) src.Pause();
    }

    private void SpawnEmbers()
    {
        _emberTimer -= Time.deltaTime;
        if (_emberTimer > 0f) return;
        _emberTimer = Random.Range(0.18f, 0.42f);
        NightMask mask = _gm.NightMask;
        foreach (Vector3 p in _gm.MapBuilder.FirePoints)
        {
            if (!InView(p) || Random.value > 0.6f) continue;
            int room = _gm.MapBuilder.Plan.RoomAt(p - new Vector3(0f, 0.6f, 0f));
            if (room >= 0 && mask != null && mask.RulesActive && mask.ViewerRoom != room) continue;
            WorldFx.Drift("ember", p + new Vector3(Random.Range(-0.28f, 0.28f), Random.Range(0f, 0.2f), 0f),
                new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(0.45f, 0.8f), 0f), Random.Range(0.7f, 1.3f), 0.95f);
        }
    }

    private void SpawnMotes(CameraFollow2D cam)
    {
        if (_night || _gm.CurrentPhase != GamePhase.day) return;
        _moteTimer -= Time.deltaTime;
        if (_moteTimer > 0f) return;
        _moteTimer = 0.32f;
        Vector3 c = cam.transform.position;
        Vector3 p = new Vector3(c.x + Random.Range(-7f, 7f), c.y + Random.Range(-4f, 4f), 0f);
        if (_gm.MapBuilder.Plan.IsOutdoors(p)) return;
        WorldFx.Drift("mote", p, new Vector3(Random.Range(-0.1f, 0.1f), Random.Range(0.03f, 0.12f), 0f), Random.Range(2.2f, 3.6f), 0.5f);
    }

    private static bool InView(Vector3 p)
    {
        Camera cam = Camera.main;
        if (cam == null) return false;
        Vector3 v = cam.WorldToViewportPoint(p);
        return v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
    }
}
