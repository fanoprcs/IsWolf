using System;
using UnityEngine;

public enum Facing
{
    Down,
    Right,
    Up,
    Left
}

/// <summary>角色的持續姿態（沒有移動、沒有一次性動作時播放）。</summary>
public enum CharacterPose
{
    Idle,
    Talk,
    Cold,
    Interact,
    Inspect,
    Ghost,
    Corpse,
    Frozen,
    Victory,
    Defeat
}

/// <summary>
/// 角色逐幀動畫狀態機（世界座標版）：
/// - 9 名角色共用同一組動畫表規格（48x64、Pivot 24,2），狼人型態為 64x64。
/// - 走路循環由「實際移動距離」推進而非時間，步幅與速度永遠吻合，遠端玩家也不會滑步。
/// - 轉身、攻擊、受擊、死亡、開槍等一次性動作播完後自動回到目前姿態，不會重置走路相位。
/// - 可見性（顯示／黑影／隱藏）由 NightMask 統一決定，本元件只負責呈現。
/// </summary>
public class CharacterView : MonoBehaviour
{
    public const float WalkCyclePx = 35f;
    public const float DragCyclePx = 28f;
    private const float TurnSeconds = 0.05f;

    private static readonly int FlashId = Shader.PropertyToID("_FlashColor");
    private static readonly int FootId = Shader.PropertyToID("_Foot");
    private static readonly Color SilhouetteColor = new Color(0.045f, 0.035f, 0.09f, 1f);

    /// <summary>踏地瞬間（每個走路循環兩次）。</summary>
    public event Action<CharacterView> Footstep;

    public Facing Facing { get; private set; }
    public CharacterPose Pose { get; private set; }
    public bool Dragging { get; set; }
    public bool IsMoving { get; private set; }
    public bool Shown { get; private set; }
    public bool Silhouette { get; private set; }
    public bool InWolfForm { get { return _wolfUntil > Time.time; } }
    public int Skin { get; private set; }
    /// <summary>額外排序偏移（像素）；屍體往上偏移，讓活人踩過時不會被屍體蓋住腳。</summary>
    public int SortBiasPx { get; set; }
    public float Alpha { get; set; }
    /// <summary>剛進入視線時的淡入進度（0..1），名牌與身體一起出現。</summary>
    public float FadeIn { get { return _fade; } }
    public Transform Body { get { return _body; } }

    private ClipSheet _sheet;
    private ClipSheet _wolfSheet;
    private Transform _body;
    private SpriteRenderer _sr;
    private SpriteRenderer _shadow;
    private MaterialPropertyBlock _mpb;

    private float _poseTime;
    private float _walkPhase;
    private int _lastWalkFrame = -1;
    private float _stillTime;
    private SpriteClip _oneShot;
    private float _oneShotTime;
    private bool _oneShotHoldEnd;
    private Action _oneShotDone;
    private Facing _turnFrom;
    private float _turnTime = 1f;
    private float _wolfUntil;
    private float _wolfAttackStart = -10f;
    private Color _flash = Color.clear;
    private float _flashTime;
    private float _flashLength = 1f;
    private float _fade = 1f;
    private Vector3 _lastPos;
    private bool _dirtyBlock = true;
    private Vector4 _foot = new Vector4(float.NaN, 0f, 0f, 0f);

    public void Setup(int skin, int phaseSeed)
    {
        Skin = WhArt.ClampSkin(skin);
        _sheet = WhArt.Character(Skin);
        _wolfSheet = WhArt.Wolf(Skin);
        Alpha = 1f;
        Shown = true;
        _poseTime = phaseSeed * 0.37f; // 讓每個角色的呼吸錯開
        _mpb = new MaterialPropertyBlock();

        _shadow = NewRenderer("Shadow", WhArt.Fx("shadow"));
        _shadow.color = new Color(1f, 1f, 1f, 0.55f);
        _sr = NewRenderer("Body", null);
        _sr.sharedMaterial = WhArt.ActorMaterial;
        _body = _sr.transform;
        _lastPos = transform.position;
        Refresh();
    }

    private SpriteRenderer NewRenderer(string childName, Sprite sprite)
    {
        GameObject go = new GameObject(childName);
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = WhArt.SpriteMaterial;
        sr.sortingLayerName = "Object";
        sr.sprite = sprite;
        return sr;
    }

    // ---------- 對外控制 ----------

    public void SetPose(CharacterPose pose)
    {
        if (Pose == pose) return;
        Pose = pose;
        _poseTime = 0f;
        if (pose == CharacterPose.Corpse || pose == CharacterPose.Frozen) SortBiasPx = 13;
        else SortBiasPx = 0;
    }

    public void Face(Facing facing, bool instant = false)
    {
        if (facing == Facing) return;
        if (!instant && _oneShot == null)
        {
            _turnFrom = Facing;
            _turnTime = 0f;
        }
        Facing = facing;
    }

    public void FaceTowards(Vector3 worldPoint)
    {
        Vector2 d = worldPoint - transform.position;
        if (d.sqrMagnitude < 0.0001f) return;
        Face(DirectionOf(d, Facing));
    }

    /// <summary>以較大的軸決定方向；斜走時維持原本朝向，避免左右抖動。</summary>
    public static Facing DirectionOf(Vector2 v, Facing current)
    {
        float ax = Mathf.Abs(v.x), ay = Mathf.Abs(v.y);
        bool vertical;
        if (Mathf.Abs(ax - ay) < 0.25f * Mathf.Max(ax, ay)) vertical = current == Facing.Up || current == Facing.Down;
        else vertical = ay > ax;
        if (vertical) return v.y > 0f ? Facing.Up : Facing.Down;
        return v.x > 0f ? Facing.Right : Facing.Left;
    }

    /// <summary>播放一次性動作；clip 不含方向字尾，會依目前朝向挑選。holdEnd = 停在最後一格直到姿態改變。</summary>
    public void PlayOnce(string clip, Action done = null, bool holdEnd = false)
    {
        SpriteClip c = _sheet.Get(clip + "_" + Suffix(Facing)) ?? _sheet.Get(clip + "_down");
        if (c == null) return;
        _oneShot = c;
        _oneShotTime = 0f;
        _oneShotHoldEnd = holdEnd;
        _oneShotDone = done;
    }

    public void CancelOnce()
    {
        _oneShot = null;
        _oneShotDone = null;
    }

    /// <summary>殺人瞬間：短暫顯露狼人原形並揮爪。</summary>
    public void ShowWolfForm(float seconds)
    {
        _wolfUntil = Time.time + seconds;
        _wolfAttackStart = Time.time + 0.12f;
    }

    public void Flash(Color color, float seconds)
    {
        _flash = color;
        _flashLength = Mathf.Max(0.01f, seconds);
        _flashTime = _flashLength;
        _dirtyBlock = true;
    }

    public void SetVisibility(bool shown, bool silhouette)
    {
        if (Shown != shown)
        {
            Shown = shown;
            _fade = 0f; // 出現時淡入；隱藏時立即消失，不外洩任何一格
        }
        if (Silhouette != silhouette)
        {
            Silhouette = silhouette;
            _dirtyBlock = true;
        }
    }

    /// <summary>瞬間移動後呼叫：避免把位移當成走路距離。</summary>
    public void ResetMotion()
    {
        _lastPos = transform.position;
        IsMoving = false;
        _stillTime = 1f;
    }

    /// <summary>把身體圖層對齊到螢幕像素格（僅影響繪製，不影響實際座標）。</summary>
    public void SetPixelPosition(Vector3 snapped)
    {
        _body.position = snapped;
        _shadow.transform.position = snapped;
        // 躺在地上的屍體依實際位置受光；站立者整個人依腳下的光線受光
        Vector4 foot = new Vector4(snapped.y, Pose == CharacterPose.Corpse && _oneShot == null ? 0f : 1f, 0f, 0f);
        if (foot == _foot) return;
        _foot = foot;
        _sr.GetPropertyBlock(_mpb);
        _mpb.SetVector(FootId, foot);
        _sr.SetPropertyBlock(_mpb);
    }

    /// <summary>腳底（或屍體中心）在畫面上的位置。</summary>
    public Vector3 FootPoint { get { return _body.position; } }

    public Vector3 HeadPoint
    {
        get { return _body.position + new Vector3(0f, (InWolfForm ? 58f : IsLying ? 24f : 50f) / WhArt.Ppu, 0f); }
    }

    public bool IsLying
    {
        get { return Pose == CharacterPose.Corpse && _oneShot == null; }
    }

    // ---------- 每幀更新 ----------

    /// <summary>由擁有者在 LateUpdate 呼叫（位置已定案之後）。</summary>
    public void Tick(float dt)
    {
        if (_sheet == null) return;

        Vector3 pos = transform.position;
        float movedPx = ((Vector2)(pos - _lastPos)).magnitude * WhArt.Ppu;
        _lastPos = pos;
        bool canWalk = Pose != CharacterPose.Corpse && Pose != CharacterPose.Frozen;

        if (canWalk && movedPx > 0.02f && movedPx < 60f)
        {
            _stillTime = 0f;
            IsMoving = true;
            _walkPhase += movedPx / (Dragging ? DragCyclePx : WalkCyclePx);
        }
        else
        {
            _stillTime += dt;
            if (_stillTime > 0.07f)
            {
                if (IsMoving) _poseTime = 0f;
                IsMoving = false;
                _walkPhase = 0f;
                _lastWalkFrame = -1;
            }
        }

        _poseTime += dt;
        _turnTime += dt;
        if (_oneShot != null)
        {
            _oneShotTime += dt;
            if (_oneShotTime >= _oneShot.Length && !_oneShotHoldEnd)
            {
                Action done = _oneShotDone;
                _oneShot = null;
                _oneShotDone = null;
                if (done != null) done();
            }
        }
        if (_flashTime > 0f)
        {
            _flashTime -= dt;
            _dirtyBlock = true;
        }
        if (Shown && _fade < 1f)
        {
            _fade = Mathf.Min(1f, _fade + dt / 0.16f);
        }
        Refresh();
    }

    private void Refresh()
    {
        bool flip = Facing == Facing.Left;
        Sprite sprite;
        if (InWolfForm)
        {
            string dir = Suffix(Facing);
            SpriteClip attack = _wolfSheet.Get("wolf_attack_" + dir);
            float at = Time.time - _wolfAttackStart;
            sprite = at >= 0f && at < attack.Length ? attack.At(at) : _wolfSheet.Get("wolf_idle_" + dir).At(Time.time);
        }
        else if (_oneShot != null)
        {
            sprite = _oneShot.At(Mathf.Min(_oneShotTime, _oneShot.Length - 0.0001f));
            if (_oneShot.Name.EndsWith("_down", StringComparison.Ordinal)) flip = false;
        }
        else if (IsMoving)
        {
            sprite = WalkSprite();
        }
        else if (_turnTime < TurnSeconds && Pose != CharacterPose.Corpse && TurnSprite(ref flip, out sprite))
        {
        }
        else
        {
            sprite = PoseSprite(ref flip);
        }

        _sr.sprite = sprite;
        _sr.flipX = flip;
        _sr.enabled = Shown;
        _shadow.enabled = Shown && Pose != CharacterPose.Ghost && Pose != CharacterPose.Corpse;
        Color c = new Color(1f, 1f, 1f, Alpha * _fade);
        _sr.color = c;
        _shadow.color = new Color(1f, 1f, 1f, 0.55f * Alpha * _fade);

        int order = SortOrder(transform.position.y) + SortBiasPx;
        _sr.sortingOrder = order;
        _shadow.sortingOrder = order - 1;

        if (_dirtyBlock)
        {
            _dirtyBlock = _flashTime > 0f;
            Color f = Silhouette ? SilhouetteColor : Color.clear;
            if (_flashTime > 0f)
            {
                float k = Mathf.Clamp01(_flashTime / _flashLength);
                f = new Color(_flash.r, _flash.g, _flash.b, _flash.a * k);
            }
            _sr.GetPropertyBlock(_mpb);
            _mpb.SetColor(FlashId, f);
            _sr.SetPropertyBlock(_mpb);
        }
    }

    private Sprite WalkSprite()
    {
        SpriteClip clip = _sheet.Get((Dragging ? "drag_" : Pose == CharacterPose.Ghost ? "ghost_" : "walk_") + Suffix(Facing));
        int count = clip.Frames.Length;
        int frame = Mathf.FloorToInt(Mathf.Repeat(_walkPhase, 1f) * count) % count;
        if (frame != _lastWalkFrame)
        {
            bool contact = frame == 0 || frame == count / 2;
            _lastWalkFrame = frame;
            if (contact && Pose != CharacterPose.Ghost && Footstep != null) Footstep(this);
        }
        return clip.Frames[frame];
    }

    private Sprite PoseSprite(ref bool flip)
    {
        string dir = Suffix(Facing);
        SpriteClip clip;
        switch (Pose)
        {
            case CharacterPose.Talk: clip = _sheet.Get("talk_" + dir); break;
            case CharacterPose.Cold: clip = _sheet.Get("cold_" + dir); break;
            case CharacterPose.Interact: clip = _sheet.Get("interact_" + dir); break;
            case CharacterPose.Inspect: clip = _sheet.Get("inspect_" + dir); break;
            case CharacterPose.Ghost: clip = _sheet.Get("ghost_" + dir); break;
            case CharacterPose.Corpse: clip = _sheet.Get("corpse_down"); break;
            case CharacterPose.Frozen: clip = _sheet.Get("frozen_down"); flip = false; break;
            case CharacterPose.Victory: clip = _sheet.Get("victory_down"); flip = false; break;
            case CharacterPose.Defeat: clip = _sheet.Get("defeat_down"); flip = false; break;
            default: clip = Dragging ? _sheet.Get("drag_" + dir) : _sheet.Get("idle_" + dir); break;
        }
        return Dragging && Pose == CharacterPose.Idle ? clip.Frames[0] : clip.At(_poseTime);
    }

    private bool TurnSprite(ref bool flip, out Sprite sprite)
    {
        Facing a = _turnFrom == Facing.Left ? Facing.Right : _turnFrom;
        Facing b = Facing == Facing.Left ? Facing.Right : Facing;
        sprite = null;
        SpriteClip clip;
        if (a == b) clip = _sheet.Get("idle_down");                          // 左右互換：經過正面
        else if (a != Facing.Right && b != Facing.Right) clip = _sheet.Get("idle_right"); // 上下互換：經過側面
        else clip = _sheet.Get("turn_" + Suffix(a) + "_" + Suffix(b));
        if (clip == null) return false;
        sprite = clip.Frames[0];
        flip = _turnFrom == Facing.Left || Facing == Facing.Left;
        return true;
    }

    public static string Suffix(Facing f)
    {
        return f == Facing.Down ? "down" : f == Facing.Up ? "up" : "right";
    }

    /// <summary>世界 Y -> 排序：越靠下越前面。全場景（道具、門、角色）共用同一公式。</summary>
    public static int SortOrder(float worldY)
    {
        return Mathf.RoundToInt(-worldY * WhArt.Ppu);
    }
}
