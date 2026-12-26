using Photon.Pun;
using UnityEngine;

/// <summary>
/// 陣亡後的幽靈：
/// - 獨立的 Ghost 預製物（不含 PlayerController／碰撞），不會覆寫原本的屍體，也不會被誤認為活人。
/// - 可穿牆自由觀戰；只有亡者看得到，存活玩家的畫面上完全不繪製（連名字與特效都沒有）。
/// </summary>
[DefaultExecutionOrder(200)]
public class GhostController : MonoBehaviour, IPunInstantiateMagicCallback
{
    public const string PrefabPath = "Players/Ghost";

    public float moveSpeed = GameConfig.GhostMoveSpeed;

    public int ActorNumber { get; private set; }
    public bool IsLocal { get { return _pv != null && _pv.IsMine; } }
    public string DisplayName { get; private set; }
    public CharacterView View { get; private set; }
    public bool VisibleToLocal { get; private set; }

    private PhotonView _pv;
    private CharacterSync _sync;
    private GameManager _gm;

    public static GhostController Spawn(Vector3 position, int skin)
    {
        GameObject go = PhotonNetwork.Instantiate(PrefabPath, position, Quaternion.identity, 0, new object[] { skin });
        return go.GetComponent<GhostController>();
    }

    private void Awake()
    {
        _pv = GetComponent<PhotonView>();
        _sync = GetComponent<CharacterSync>();
        DisplayName = string.Empty;
    }

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        object[] data = info.photonView.InstantiationData;
        int skin = data != null && data.Length > 0 ? (int)data[0] : 1;
        ActorNumber = info.photonView.OwnerActorNr;
        View = gameObject.AddComponent<CharacterView>();
        View.Setup(skin, ActorNumber);
        View.SetPose(CharacterPose.Ghost);
        View.Alpha = 0.72f;
        View.SortBiasPx = 400; // 幽靈浮在場景之上

        _gm = GameManager.Instance;
        if (_gm != null)
        {
            PlayerSlotData slot = _gm.GetPlayerDataByActor(ActorNumber);
            if (slot != null) DisplayName = slot.NickName;
            gameObject.name = DisplayName + "(ghost)";
            _gm.RegisterPlayerGhost(this);
        }
        RefreshVisibility();
        if (VisibleToLocal)
        {
            WorldFx.Play("puff_ghost", transform.position + new Vector3(0f, 0.8f, 0f), 0.07f, 420);
            Sfx.PlayAt("ghost", transform.position, 9f, 0.7f);
        }
        if (IsLocal && CameraFollow2D.Instance != null) CameraFollow2D.Instance.SetTarget(transform);
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.UnregisterPlayerGhost(this);
    }

    /// <summary>依本地玩家生死決定是否看得到此幽靈。</summary>
    public void RefreshVisibility()
    {
        bool viewerAlive = _gm != null && _gm.isPlayerAlive;
        VisibleToLocal = VisibilityRules.ForGhost(viewerAlive, IsLocal) == EntityVisibility.Visible;
        if (View != null) View.SetVisibility(VisibleToLocal, false);
    }

    public void TeleportTo(Vector3 worldPos)
    {
        transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
        View.ResetMotion();
        if (!IsLocal) return;
        if (_sync != null) _sync.MarkTeleport();
        if (CameraFollow2D.Instance != null) CameraFollow2D.Instance.SetTarget(transform, true);
    }

    private void Update()
    {
        if (View == null) return;
        if (!IsLocal)
        {
            if (_sync != null) _sync.TickRemote();
            return;
        }
        PlayerController body = _gm != null ? _gm.GetPlayerBodyByActor(ActorNumber) : null;
        if (body != null && !body.allowMovement) return;
        Vector2 input = GameInput.Move;
        if (input.sqrMagnitude < 0.01f) return;
        Vector3 p = transform.position + (Vector3)(input * moveSpeed * Time.deltaTime);
        CameraFollow2D cam = CameraFollow2D.Instance;
        if (cam != null && cam.useBounds)
        {
            p.x = Mathf.Clamp(p.x, cam.mapBounds.xMin + 1f, cam.mapBounds.xMax - 1f);
            p.y = Mathf.Clamp(p.y, cam.mapBounds.yMin + 1f, cam.mapBounds.yMax - 1f);
        }
        transform.position = p;
        View.Face(CharacterView.DirectionOf(input, View.Facing));
    }

    private void LateUpdate()
    {
        if (View == null) return;
        RefreshVisibility();
        if (IsLocal && _sync != null)
        {
            _sync.SendFacing = View.Facing;
            _sync.SendPose = CharacterPose.Ghost;
        }
        else if (_sync != null && _sync.HasRemoteState)
        {
            View.Face(_sync.RemoteFacing);
        }
        View.Tick(Time.deltaTime);
        CameraFollow2D cam = CameraFollow2D.Instance;
        if (cam != null) View.SetPixelPosition(cam.SnapToPixel(transform.position, cam.target == transform));
    }
}
