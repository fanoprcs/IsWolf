using UnityEngine;

/// <summary>
/// 音效播放捷徑：所有音效以名稱取用（Resources/WH/Audio），音量統一受設定中的音效音量控制。
/// - Play：介面與全域音效（2D）。
/// - PlayAt / PlayOn：室內聲響（腳步、門），幾步之外就聽不清楚，超過半徑完全無聲。
/// - PlayFar：傳得遠的聲響（獵殺、槍聲），越遠越小但不會消失。
/// 聽者位置由攝影機跟隨目標決定，全遊戲只有一個 AudioListener。
/// </summary>
public static class Sfx
{
    private const int PoolSize = 12;

    // 沿用原本房門音源的衰減形狀：近處清楚，約三分之一距離後迅速變小
    private static readonly AnimationCurve Falloff = new AnimationCurve(
        new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.3f, 0.77f, -1.8f, -1.8f), new Keyframe(0.45f, 0.35f, -1.4f, -1.4f),
        new Keyframe(0.74f, 0.085f, -0.35f, -0.35f), new Keyframe(1f, 0f, -0.12f, 0f));

    private static Transform _ear;
    private static AudioSource[] _pool;
    private static int _next;

    private static float Volume
    {
        get { return MusicPlayer.Instance != null ? MusicPlayer.Instance.SfxVolume : 0.85f; }
    }

    /// <summary>建立唯一的 AudioListener 與場景音效池（跨場景常駐）。</summary>
    public static void Initialize(Transform persistentRoot)
    {
        if (_ear != null) return;
        GameObject ear = new GameObject("Ear");
        ear.transform.SetParent(persistentRoot, false);
        ear.AddComponent<AudioListener>();
        _ear = ear.transform;

        _pool = new AudioSource[PoolSize];
        for (int i = 0; i < PoolSize; i++)
        {
            GameObject go = new GameObject("Sfx" + i);
            go.transform.SetParent(persistentRoot, false);
            _pool[i] = go.AddComponent<AudioSource>();
            _pool[i].playOnAwake = false;
        }
    }

    public static void MoveListener(Vector3 position)
    {
        if (_ear != null) _ear.position = new Vector3(position.x, position.y, 0f);
    }

    public static void ConfigurePositional(AudioSource src, float radius)
    {
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.dopplerLevel = 0f;
        src.spread = 60f;
        src.rolloffMode = AudioRolloffMode.Custom;
        src.maxDistance = radius;
        src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Falloff);
    }

    private static AudioSource Rent()
    {
        if (_pool == null) return null;
        for (int i = 0; i < PoolSize; i++)
        {
            _next = (_next + 1) % PoolSize;
            if (!_pool[_next].isPlaying) return _pool[_next];
        }
        _next = (_next + 1) % PoolSize;
        return _pool[_next];
    }

    public static void Play(string name, float volume = 1f, float pitch = 1f)
    {
        AudioClip clip = WhArt.Sound(name);
        AudioSource src = Rent();
        if (clip == null || src == null) return;
        src.Stop();
        src.spatialBlend = 0f;
        src.pitch = pitch;
        src.volume = Volume * volume;
        src.clip = clip;
        src.Play();
    }

    public static void PlayAt(string name, Vector3 position, float radius, float volume = 1f, float pitch = 1f)
    {
        if (_ear != null && ((Vector2)(position - _ear.position)).sqrMagnitude > radius * radius) return;
        AudioClip clip = WhArt.Sound(name);
        AudioSource src = Rent();
        if (clip == null || src == null) return;
        src.Stop();
        ConfigurePositional(src, radius);
        PlayFrom(src, clip, position, volume, pitch);
    }

    /// <param name="full">這個距離以內是原始音量，之後每遠一倍減半。</param>
    public static void PlayFar(string name, Vector3 position, float full, float volume = 1f)
    {
        AudioClip clip = WhArt.Sound(name);
        AudioSource src = Rent();
        if (clip == null || src == null) return;
        src.Stop();
        ConfigurePositional(src, 500f);
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = full;
        PlayFrom(src, clip, position, volume, 1f);
    }

    private static void PlayFrom(AudioSource src, AudioClip clip, Vector3 position, float volume, float pitch)
    {
        src.transform.position = new Vector3(position.x, position.y, 0f);
        src.pitch = pitch;
        src.volume = Volume * volume;
        src.clip = clip;
        src.Play();
    }

    public static void PlayOn(AudioSource src, string name, float volume = 1f)
    {
        AudioClip clip = WhArt.Sound(name);
        if (src == null || clip == null) return;
        src.PlayOneShot(clip, Volume * volume);
    }
}
