using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// 玩家本體控制器（存活角色與陣亡後的實體屍體）：
/// - 本地玩家以 Rigidbody2D 速度移動；位置與姿態由 CharacterSync 同步，逐幀動畫由 CharacterView 呈現。
/// - 所在空間（哪間客房／走廊／大門外）每幀由實際座標對照平面資料得出，不依賴觸發器，永遠與畫面一致。
/// - 採具名鎖定計數（AddMovementLock / RemoveMovementLock），筆記本、電腦、聊天室、讀條互不覆蓋。
/// - 陣亡後保留為可檢驗、可搬運的屍體；玩家離線後由 CreateStandIn 建立的替身接手，屍體不會憑空消失。
/// </summary>
[DefaultExecutionOrder(200)]
public class PlayerController : MonoBehaviour, IPunInstantiateMagicCallback
{
    [Tooltip("角色外觀編號 1..9")]
    public int skinId = 1;
    public float moveSpeed = GameConfig.BaseMoveSpeed;
    public Careers playerCareer;
    public bool allowMovement = true;

    public int ActorNumber { get; private set; }
    public int SlotIndex { get; private set; }
    public int AssignedRoomIndex { get; private set; }
    public bool IsLocal { get { return PhotonNetwork.LocalPlayer != null && ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber; } }
    public bool IsAlive { get; private set; }
    public bool IsInsideRoom { get { return CurrentRoomIndex >= 0; } }
    public int CurrentRoomIndex { get; private set; }
    public bool IsOutsideLodge { get; private set; }
    public LodgeZone Zone { get; private set; }

    public int DraggingCorpseActorNumber { get; private set; }
    public int DraggedByActorNumber { get; private set; }
    public bool IsDraggingCorpse { get { return DraggingCorpseActorNumber > 0; } }
    public bool IsBeingDragged { get { return DraggedByActorNumber > 0; } }

    public CharacterView View { get; private set; }
    public EntityVisibility Visibility { get; private set; }
    public string DisplayName { get; private set; }
    /// <summary>頭頂短暫標籤（狼人現形、獵人開槍）。</summary>
    public string TagText { get; private set; }
    public Color TagColor { get; private set; }

    private static readonly Vector2 ColliderSize = new Vector2(0.44f, 0.12f);

    private readonly HashSet<string> _movementLocks = new HashSet<string>();
    private GameManager _gm;
    private CharacterSync _sync;
    private Rigidbody2D _rb;
    private BoxCollider2D _col;
    private Vector2 _moveInput;
    private float _interactUntil;
    private CharacterPose _heldPose = CharacterPose.Idle;
    private float _idleTime;
    private float _tagUntil;
    private float _breathTimer;
    private bool _registered;
    private bool _zoneKnown;
    private Vector3 _dropTarget;
    private float _dropTime;

    public bool CanMoveNow
    {
        get { return allowMovement && _movementLocks.Count == 0 && IsAlive; }
    }

    // ---------- 建立 ----------

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _col = GetComponent<BoxCollider2D>();
        _sync = GetComponent<CharacterSync>();
        IsAlive = true;
        CurrentRoomIndex = -1;
        DraggingCorpseActorNumber = -1;
        DraggedByActorNumber = -1;
        DisplayName = string.Empty;
        View = GetComponent<CharacterView>();
        if (View == null) View = gameObject.AddComponent<CharacterView>();
        View.Setup(skinId, skinId);
        View.Footstep += OnFootstep;
    }

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        ActorNumber = info.photonView.OwnerActorNr;
        Bind();
    }

    /// <summary>建立不含網路元件的替身（離線者留下的屍體，或重新連線時補回的屍體）。</summary>
    public static PlayerController CreateStandIn(PlayerSlotData data, Vector3 position)
    {
        GameObject go = new GameObject(data.NickName + "(body)");
        go.transform.position = new Vector3(position.x, position.y, 0f);
        Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        go.AddComponent<BoxCollider2D>().isTrigger = true;
        go.SetActive(false);
        PlayerController pc = go.AddComponent<PlayerController>();
        pc.skinId = data.SkinId;
        go.SetActive(true);
        pc.ActorNumber = data.ActorNumber;
        pc.Bind();
        return pc;
    }

    /// <summary>與對局名冊綁定：名字、職業、生死一律以名冊為準，不會出現預設或錯誤的名字。</summary>
    public void Bind()
    {
        _gm = GameManager.Instance;
        if (_gm == null || ActorNumber <= 0) return;
        PlayerSlotData data = _gm.GetPlayerDataByActor(ActorNumber);
        if (data != null)
        {
            SlotIndex = data.SlotIndex;
            AssignedRoomIndex = data.RoomIndex;
            playerCareer = data.Career;
            DisplayName = data.NickName;
            gameObject.name = data.NickName + "(player)";
        }
        _gm.RegisterPlayerBody(this);
        _registered = true;

        if (_col != null)
        {
            _col.offset = new Vector2(0f, 0.1f);
            _col.size = ColliderSize;
            _col.edgeRadius = 0.05f;
            // 玩家之間不互相阻擋：不會卡在門口，也不會因為撞到看不見的人而洩漏位置
            _col.isTrigger = !IsLocal;
        }
        if (_rb != null)
        {
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.bodyType = IsLocal ? RigidbodyType2D.Dynamic : RigidbodyType2D.Kinematic;
            _rb.interpolation = IsLocal ? RigidbodyInterpolation2D.Interpolate : RigidbodyInterpolation2D.None;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }
        if (data != null && !data.IsAlive) MarkDead(data.CauseOfDeath, true);
        if (IsLocal && IsAlive && CameraFollow2D.Instance != null) CameraFollow2D.Instance.SetTarget(transform, true);
    }

    private void Start()
    {
        if (!_registered) Bind();
    }

    private void OnDestroy()
    {
        if (View != null) View.Footstep -= OnFootstep;
        if (GameManager.Instance != null) GameManager.Instance.OnBodyDestroyed(this);
    }

    // ---------- 移動鎖定 ----------

    public void AddMovementLock(string reason)
    {
        _movementLocks.Add(string.IsNullOrEmpty(reason) ? "default" : reason);
        allowMovement = false;
        _moveInput = Vector2.zero;
        if (_rb != null && IsLocal && _rb.bodyType == RigidbodyType2D.Dynamic) _rb.velocity = Vector2.zero;
    }

    public void RemoveMovementLock(string reason)
    {
        _movementLocks.Remove(string.IsNullOrEmpty(reason) ? "default" : reason);
        allowMovement = _movementLocks.Count == 0;
    }

    public void ClearMovementLocks()
    {
        _movementLocks.Clear();
        allowMovement = true;
    }

    // ---------- 位置 ----------

    /// <summary>瞬間移動。所有客戶端都會在階段切換時各自呼叫，遠端角色也不會滑行。</summary>
    public void TeleportTo(Vector3 worldPosition, Facing facing = Facing.Down)
    {
        Vector3 p = new Vector3(worldPosition.x, worldPosition.y, 0f);
        transform.position = p;
        if (_rb != null)
        {
            _rb.position = p;
            if (_rb.bodyType == RigidbodyType2D.Dynamic) _rb.velocity = Vector2.zero;
        }
        View.Face(facing, true);
        View.CancelOnce();
        View.ResetMotion();
        _heldPose = CharacterPose.Idle;
        _idleTime = 0f;
        if (IsLocal)
        {
            if (_sync != null) _sync.MarkTeleport();
            if (IsAlive && CameraFollow2D.Instance != null) CameraFollow2D.Instance.SetTarget(transform, true);
        }
        else if (_sync != null)
        {
            _sync.ForceRemotePosition(0.6f);
        }
    }

    /// <summary>小幅推移（關門時離開門洞），保留走路狀態。</summary>
    public void Nudge(Vector2 position)
    {
        if (!IsLocal || _rb == null) return;
        _rb.position = position;
        transform.position = new Vector3(position.x, position.y, 0f);
    }

    /// <summary>由 NightMask 每幀呼叫：依實際座標更新所在空間。</summary>
    public void UpdateOccupancy(LodgePlan plan)
    {
        Vector2 p = transform.position;
        CurrentRoomIndex = plan.RoomAt(p);
        bool outside = plan.IsOutdoors(p);
        LodgeZone zone = plan.ZoneAt(p);
        bool zoneChanged = !_zoneKnown || zone != Zone;
        if (IsLocal && IsAlive && _gm != null && _gm.gameStart)
        {
            if (outside != IsOutsideLodge || !_zoneKnown) _gm.NotifyLocalOutdoorState(outside);
            if (zoneChanged && zone != LodgeZone.Wall) GameEventBus.RaiseLocalAreaChanged(AreaName(zone));
            _zoneKnown = true;
        }
        IsOutsideLodge = outside;
        if (zone != LodgeZone.Wall) Zone = zone;
    }

    /// <summary>區域提示文字；客房會一併標明住客。</summary>
    private string AreaName(LodgeZone zone)
    {
        string area = LodgePlan.ZoneName(zone, CurrentRoomIndex);
        if (zone != LodgeZone.GuestRoom) return area;
        PlayerSlotData owner = _gm.GetPlayerByRoomIndex(CurrentRoomIndex);
        return area + "・" + (owner != null ? UiKit.Plain(owner.NickName) : "空房");
    }

    // ---------- 每幀 ----------

    private void Update()
    {
        if (DraggedByActorNumber > 0)
        {
            FollowDragger();
            return;
        }
        if (_dropTime > 0f)
        {
            _dropTime -= Time.deltaTime;
            transform.position = Vector3.MoveTowards(transform.position, _dropTarget, Time.deltaTime * 5f);
            return;
        }
        if (!IsLocal)
        {
            if (_sync != null && _sync.HasRemoteState && IsAlive) _sync.TickRemote();
            return;
        }
        if (!IsAlive) return;

        _moveInput = CanMoveNow ? GameInput.Move : Vector2.zero;
        if (_moveInput.sqrMagnitude > 0.01f)
        {
            _heldPose = CharacterPose.Idle;
            // 拖曳時面向屍體（倒退走），否則面向移動方向
            View.Face(CharacterView.DirectionOf(IsDraggingCorpse ? -_moveInput : _moveInput, View.Facing));
        }
    }

    private void FixedUpdate()
    {
        if (!IsLocal || !IsAlive || _rb == null || _rb.bodyType != RigidbodyType2D.Dynamic) return;
        float speed = IsDraggingCorpse ? moveSpeed * GameConfig.DragCorpseSpeedMultiplier : moveSpeed;
        _rb.velocity = Vector2.MoveTowards(_rb.velocity, _moveInput * speed, 60f * Time.fixedDeltaTime);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        View.Dragging = IsDraggingCorpse;
        if (IsAlive)
        {
            if (IsLocal)
            {
                View.SetPose(LocalPose(dt));
                if (_sync != null)
                {
                    _sync.SendFacing = View.Facing;
                    // 只有醫生會做檢驗動作，不同步給別人，避免姿勢洩漏身分
                    _sync.SendPose = View.Pose == CharacterPose.Inspect ? CharacterPose.Idle : View.Pose;
                }
            }
            else if (_sync != null && _sync.HasRemoteState)
            {
                View.Face(_sync.RemoteFacing);
                View.SetPose(_sync.RemotePose <= CharacterPose.Inspect ? _sync.RemotePose : CharacterPose.Idle);
            }
            if (!IsLocal && _sync != null)
            {
                // 對方斷線時房主會暫時代為同步，需沿用目前的朝向與姿態
                _sync.SendFacing = View.Facing;
                _sync.SendPose = View.Pose;
            }
        }
        View.Tick(dt);

        CameraFollow2D cam = CameraFollow2D.Instance;
        if (cam != null) View.SetPixelPosition(cam.SnapToPixel(transform.position, cam.target == transform));
        if (TagText != null && Time.time > _tagUntil) TagText = null;
        UpdateBreath(dt);
    }

    private CharacterPose LocalPose(float dt)
    {
        bool moving = _moveInput.sqrMagnitude > 0.01f;
        _idleTime = moving ? 0f : _idleTime + dt;
        if (moving) return CharacterPose.Idle;
        if (_heldPose != CharacterPose.Idle) return _heldPose;
        if (Time.time < _interactUntil) return CharacterPose.Interact;
        if (IsOutsideLodge && _idleTime > 1.1f) return CharacterPose.Cold;
        return CharacterPose.Idle;
    }

    /// <summary>短暫的互動動作（開關門、敲門、操作電腦）。</summary>
    public void PlayInteract(Vector3 lookAt)
    {
        if (!IsAlive) return;
        View.FaceTowards(lookAt);
        _interactUntil = Time.time + 0.36f;
    }

    /// <summary>持續動作（讀條、驗屍、使用電腦）；傳 Idle 結束。</summary>
    public void HoldPose(CharacterPose pose, Vector3? lookAt = null)
    {
        if (!IsAlive) return;
        if (lookAt.HasValue) View.FaceTowards(lookAt.Value);
        _heldPose = pose;
    }

    private void OnFootstep(CharacterView view)
    {
        if (!view.Shown || Visibility == EntityVisibility.Hidden) return;
        bool snow = Zone == LodgeZone.Outdoors;
        string floor = snow ? "snow" : Zone == LodgeZone.Kitchen || Zone == LodgeZone.Bath ? "tile" : Zone == LodgeZone.Lobby || Zone == LodgeZone.Living ? "rug" : "wood";
        Vector3 p = transform.position;
        // 腳步聲只在看得到對方時才會播放，避免「聽聲辨位」成為新的資訊來源
        if (Visibility != EntityVisibility.Silhouette)
        {
            Sfx.PlayAt("step_" + floor + "_" + UnityEngine.Random.Range(0, 3), p, 5f, IsLocal ? 0.34f : 0.24f, UnityEngine.Random.Range(0.94f, 1.06f));
        }
        if (Silhouetted) return;
        WorldFx.Play(snow ? "step_snow" : "step_dust", p + new Vector3(0f, 0.02f, 0f), 0.07f, 2);
        if (snow)
        {
            bool side = view.Facing == Facing.Left || view.Facing == Facing.Right;
            WorldFx.Decal(side ? "foot_h" : "foot_v", p + new Vector3(UnityEngine.Random.Range(-0.08f, 0.08f), 0f, 0f), 9f, 0.7f);
        }
    }

    private bool Silhouetted
    {
        get { return Visibility == EntityVisibility.Silhouette; }
    }

    private void UpdateBreath(float dt)
    {
        if (!IsAlive || !IsOutsideLodge || Visibility != EntityVisibility.Visible || View.InWolfForm) return;
        _breathTimer -= dt;
        if (_breathTimer > 0f) return;
        _breathTimer = UnityEngine.Random.Range(1.7f, 2.6f);
        bool left = View.Facing == Facing.Left;
        if (View.Facing == Facing.Up) return;
        WorldFx.Play("breath", transform.position + new Vector3(left ? -0.36f : 0.22f, 0.86f, 0f), 0.16f, 30, left);
    }

    // ---------- 可見性 ----------

    public void ApplyVisibility(EntityVisibility v)
    {
        Visibility = v;
        View.SetVisibility(v != EntityVisibility.Hidden, v == EntityVisibility.Silhouette);
    }

    /// <summary>名牌是否應該顯示。</summary>
    public bool NameVisible
    {
        get { return Visibility == EntityVisibility.Visible; }
    }

    // ---------- 死亡與屍體 ----------

    /// <summary>標記陣亡並轉為可檢驗、可搬運的屍體。instant = 直接呈現倒地狀態（重新連線或離線替身）。</summary>
    public void MarkDead(DeathCause cause, bool instant = false)
    {
        IsAlive = false;
        DraggingCorpseActorNumber = -1;
        _moveInput = Vector2.zero;
        _heldPose = CharacterPose.Idle;
        if (_rb != null)
        {
            if (_rb.bodyType == RigidbodyType2D.Dynamic) _rb.velocity = Vector2.zero;
            _rb.bodyType = RigidbodyType2D.Kinematic;
            _rb.interpolation = RigidbodyInterpolation2D.None;
        }
        if (_col != null) _col.isTrigger = true;

        bool frozen = cause == DeathCause.ExileFreeze;
        if (instant)
        {
            View.CancelOnce();
            View.SetPose(frozen ? CharacterPose.Frozen : CharacterPose.Corpse);
        }
        else if (frozen)
        {
            View.SetPose(CharacterPose.Frozen);
            View.Flash(new Color(0.72f, 0.9f, 1f, 0.9f), 0.5f);
        }
        else
        {
            View.PlayOnce("hit", () => View.PlayOnce("death"));
            View.SetPose(CharacterPose.Corpse);
        }
    }

    public void SetDraggingCorpse(int corpseActorNumber)
    {
        DraggingCorpseActorNumber = corpseActorNumber;
    }

    public void SetDraggedBy(int draggerActorNumber)
    {
        DraggedByActorNumber = draggerActorNumber;
    }

    /// <summary>放下屍體：所有客戶端收斂到搬運者送出的最終位置。</summary>
    public void DropAt(Vector3 position)
    {
        DraggedByActorNumber = -1;
        _dropTarget = new Vector3(position.x, position.y, 0f);
        _dropTime = 0.3f;
        if (_sync != null) _sync.ForceRemotePosition(1f);
    }

    /// <summary>被拖曳時跟在搬運者面前半步（所有客戶端以同一公式計算）。</summary>
    private void FollowDragger()
    {
        PlayerController dragger = _gm != null ? _gm.GetPlayerBodyByActor(DraggedByActorNumber) : null;
        if (dragger == null || !dragger.IsAlive)
        {
            DraggedByActorNumber = -1;
            return;
        }
        const float reach = 0.62f;
        Vector2 me = transform.position, hand = dragger.transform.position;
        Vector2 delta = me - hand;
        if (delta.magnitude > reach) me = hand + delta.normalized * reach;
        transform.position = new Vector3(me.x, me.y, 0f);
    }

    // ---------- 事件特效 ----------

    public void ShowTag(string text, Color color, float seconds)
    {
        TagText = text;
        TagColor = color;
        _tagUntil = Time.time + seconds;
    }

    /// <summary>狼人殺人瞬間：黑霧中顯露狼人原形並揮爪。</summary>
    public void PlayWolfTransformFlash(Vector3 victimPosition, float duration = 1.4f)
    {
        View.FaceTowards(victimPosition);
        View.ShowWolfForm(duration);
        if (Visibility == EntityVisibility.Hidden) return;
        ShowTag("狼人現形！", UiTheme.Danger, duration);
        Vector3 c = transform.position + new Vector3(0f, 0.75f, 0f);
        WorldFx.Play("puff_dark", c, 0.05f, 40);
        WorldFx.Glow(c, 70f, new Color(0.9f, 0.12f, 0.2f), 0.9f, 0.5f);
        StartCoroutine(RevertPuff(duration));
    }

    private System.Collections.IEnumerator RevertPuff(float duration)
    {
        yield return new WaitForSeconds(Mathf.Max(0.1f, duration - 0.14f));
        if (Visibility != EntityVisibility.Hidden) WorldFx.Play("puff_dark", transform.position + new Vector3(0f, 0.75f, 0f), 0.045f, 40);
    }

    /// <summary>獵人開槍瞬間：舉槍、槍口火光與彈道，並短暫暴露獵人身分。</summary>
    public void PlayHunterRevealFlash(Vector3 targetPos, float duration = 1.6f)
    {
        View.FaceTowards(targetPos);
        View.PlayOnce("shoot");
        if (Visibility == EntityVisibility.Hidden) return;
        ShowTag("獵人開槍！", UiTheme.Amber, duration);
        Vector3 muzzle = transform.position + MuzzleOffset(View.Facing);
        string dir = CharacterView.Suffix(View.Facing);
        WorldFx.Play("muzzle_" + dir, muzzle, 0.05f, View.Facing == Facing.Up ? -2 : 36, View.Facing == Facing.Left);
        WorldFx.Glow(muzzle, 120f, new Color(1f, 0.82f, 0.45f), 1.5f, 0.28f);
        WorldFx.Tracer(muzzle, targetPos + new Vector3(0f, 0.6f, 0f));
    }

    private static Vector3 MuzzleOffset(Facing f)
    {
        switch (f)
        {
            case Facing.Up: return new Vector3(0.1f, 1.25f, 0f);
            case Facing.Down: return new Vector3(-0.1f, 0.32f, 0f);
            case Facing.Left: return new Vector3(-0.78f, 0.68f, 0f);
            default: return new Vector3(0.78f, 0.68f, 0f);
        }
    }
}
