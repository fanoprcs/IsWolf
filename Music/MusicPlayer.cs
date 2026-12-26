using System.Collections;
using UnityEngine;

/// <summary>
/// 背景音樂與音量設定（跨場景 DontDestroyOnLoad）：
/// - 三首曲目：選單與等候廳、白天、夜晚；切換時平滑淡入淡出。
/// - 音樂／音效音量即時套用並存入 PlayerPrefs；所有音效一律由 Sfx 播放並讀取這裡的音效音量。
/// </summary>
public class MusicPlayer : MonoBehaviour
{
    public static MusicPlayer Instance { get; private set; }

    public AudioClip lobbyBackgroundMusic;
    public AudioClip dayBackgroundMusic;
    public AudioClip nightBackgroundMusic;

    private const string PrefMusicVol = "wh_music_vol";
    private const string PrefSfxVol = "wh_sfx_vol";
    private const float FadeSeconds = 0.65f;

    public float MusicVolume { get; private set; }
    public float SfxVolume { get; private set; }

    private AudioSource _bgmSource;
    private AudioClip _wanted;
    private Coroutine _fadeRoutine;
    private float _fade = 1f;       // 換曲淡入淡出
    private float _duck = 1f;       // 重大事件時短暫壓低
    private float _duckTarget = 1f;
    private float _duckSpeed = 1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        _bgmSource = GetComponent<AudioSource>();
        if (_bgmSource == null) _bgmSource = gameObject.AddComponent<AudioSource>();
        _bgmSource.loop = true;
        _bgmSource.playOnAwake = false;
        _bgmSource.spatialBlend = 0f;
        MusicVolume = PlayerPrefs.GetFloat(PrefMusicVol, 0.55f);
        SfxVolume = PlayerPrefs.GetFloat(PrefSfxVol, 0.85f);
        ApplyVolume();
    }

    public void SetMusicVolume(float value)
    {
        MusicVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefMusicVol, MusicVolume);
        ApplyVolume();
    }

    public void SetSfxVolume(float value)
    {
        SfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefSfxVol, SfxVolume);
    }

    private void ApplyVolume()
    {
        _bgmSource.volume = MusicVolume * _fade * _duck;
    }

    private void Update()
    {
        if (Mathf.Approximately(_duck, _duckTarget)) return;
        _duck = Mathf.MoveTowards(_duck, _duckTarget, Time.unscaledDeltaTime * _duckSpeed);
        ApplyVolume();
    }

    /// <summary>把音樂壓低到指定比例（1 = 恢復），讓關鍵時刻的音效更突出。</summary>
    public void Duck(float level, float seconds)
    {
        _duckTarget = Mathf.Clamp01(level);
        _duckSpeed = 1f / Mathf.Max(0.05f, seconds);
    }

    public void PlayLobbyMusic() { SwitchBgm(lobbyBackgroundMusic); }
    public void PlayDayMusic() { SwitchBgm(dayBackgroundMusic); }
    public void PlayNightMusic() { SwitchBgm(nightBackgroundMusic); }

    public void SwitchBgm(AudioClip targetClip)
    {
        Duck(1f, 0.8f);
        if (targetClip == null || (_wanted == targetClip && _bgmSource.isPlaying)) return;
        _wanted = targetClip;
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(Crossfade(targetClip));
    }

    private IEnumerator Crossfade(AudioClip next)
    {
        // 換曲途中又切回原曲時，直接把音量淡回來即可
        if (_bgmSource.clip != next || !_bgmSource.isPlaying)
        {
            while (_bgmSource.isPlaying && _fade > 0f)
            {
                _fade = Mathf.MoveTowards(_fade, 0f, Time.unscaledDeltaTime / FadeSeconds);
                ApplyVolume();
                yield return null;
            }
            _fade = 0f;
            ApplyVolume();
            _bgmSource.clip = next;
            _bgmSource.Play();
        }
        while (_fade < 1f)
        {
            _fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime / FadeSeconds);
            ApplyVolume();
            yield return null;
        }
        _fadeRoutine = null;
    }
}
