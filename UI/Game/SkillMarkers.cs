using UnityEngine;

/// <summary>
/// 地面標記：能力目標腳下的紅圈、可互動對象的圈、獵人射程，以及傳送後短暫提示「這是你」的圈。
/// 只在本地畫面顯示，且目標必須對本地玩家可見。
/// </summary>
[DefaultExecutionOrder(290)]
public class SkillMarkers : MonoBehaviour
{
    private SpriteRenderer _target;
    private SpriteRenderer _range;
    private SpriteRenderer _self;
    private GameManager _gm;
    private float _selfUntil;
    private float _rangeAlpha;

    /// <summary>滑鼠停在能力格上時預覽射程。</summary>
    public static bool PreviewRange { get; set; }

    private void Awake()
    {
        _target = NewMarker("SkillTarget");
        _range = NewMarker("SkillRange");
        _self = NewMarker("SelfRing");
        GameEventBus.OnPhaseChanged += OnPhase;
    }

    private void OnDestroy()
    {
        PreviewRange = false;
        GameEventBus.OnPhaseChanged -= OnPhase;
    }

    private void OnPhase(GamePhase phase, int day, float seconds)
    {
        _selfUntil = Time.time + 3f;
    }

    private SpriteRenderer NewMarker(string markerName)
    {
        GameObject go = new GameObject(markerName);
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = WhArt.SpriteMaterial;
        sr.sortingLayerName = "Ground";
        sr.sortingOrder = 8;
        sr.enabled = false;
        return sr;
    }

    private void LateUpdate()
    {
        if (_gm == null) _gm = GameManager.Instance;
        PlayerController me = _gm != null && _gm.gameStart ? _gm.GetLocalPlayerController() : null;
        bool active = me != null && me.IsAlive && _gm.CurrentPhase != GamePhase.gameOver && !_gm.PhaseChanging;
        CareerSkill skill = active ? _gm.Skill : null;
        PlayerController target = skill != null ? skill.SkillTarget : null;

        bool showTarget = target != null && target.Visibility != EntityVisibility.Hidden;
        _target.enabled = showTarget;
        if (showTarget) Place(_target, skill.MarkerSprite, target, 1f);

        bool hunter = skill is HunterBehaviors && !((HunterBehaviors)skill).alreadyUsed && _gm.CurrentPhase == GamePhase.night;
        float want = hunter ? (PreviewRange ? 0.9f : showTarget ? 0.45f : 0f) : 0f;
        _rangeAlpha = Mathf.MoveTowards(_rangeAlpha, want, Time.deltaTime * 4f);
        _range.enabled = active && _rangeAlpha > 0.02f;
        if (_range.enabled)
        {
            _range.sprite = WhArt.Fx("range_hunter");
            _range.transform.position = me.View.Body.position + new Vector3(0f, 0.1f, 0f);
            _range.color = new Color(1f, 1f, 1f, Mathf.Round(_rangeAlpha * 8f) / 8f);
        }

        float left = _selfUntil - Time.time;
        bool self = active && left > 0f && (_gm.CurrentPhase == GamePhase.night || _gm.CurrentPhase == GamePhase.day || _gm.CurrentPhase == GamePhase.discussion);
        _self.enabled = self;
        if (self) Place(_self, "ring_self", me, Mathf.Clamp01(left / 0.5f));
    }

    private static void Place(SpriteRenderer sr, string sprite, PlayerController body, float alpha)
    {
        Sprite[] frames = WhArt.Frames("fx", sprite);
        sr.sprite = frames[Mathf.FloorToInt(Time.time / 0.28f) % frames.Length];
        sr.transform.position = body.View.Body.position + new Vector3(0f, 1f / WhArt.Ppu, 0f);
        sr.color = new Color(1f, 1f, 1f, alpha);
    }
}
