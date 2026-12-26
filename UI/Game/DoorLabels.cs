using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 客房門牌旁的住客名字：讓所有人一眼看出哪間房屬於誰，沒有住客的房間標示「空房」。
/// 房間分配整場不變且人人皆知，因此不受夜晚視野規則影響，只跟著場景明暗降低存在感。
/// </summary>
[DefaultExecutionOrder(295)]
public class DoorLabels : UiScreen
{
    /// <summary>門牌右緣（相對於門檻中心，美術像素）；互動提示也以此高度為上限，避免蓋住名字。</summary>
    public static readonly Vector3 SignEdge = new Vector3(26f, 65.5f, 0f) / WhArt.Ppu;

    private sealed class Entry
    {
        public DoorBehaviors Door;
        public Text Label;
        public RectTransform Rect;
        public float Show = 1f;
    }

    private readonly List<Entry> _entries = new List<Entry>();
    private RectTransform _root;
    private CanvasGroup _group;
    private GameManager _gm;
    private float _alpha = 1f;
    private bool _stale = true;

    private void Awake()
    {
        _root = NewRoot(UiLayer.Names, "DoorLabels");
        _root.SetAsFirstSibling(); // 永遠墊在玩家名牌下方
        _group = UiKit.Group(_root);
        _group.blocksRaycasts = false;
        GameEventBus.OnPhaseChanged += OnPhase;
    }

    protected override void OnDestroy()
    {
        GameEventBus.OnPhaseChanged -= OnPhase;
        base.OnDestroy();
    }

    private void OnPhase(GamePhase phase, int day, float seconds)
    {
        _stale = true;
    }

    private void Rebuild()
    {
        _stale = false;
        UiKit.Clear(_root);
        _entries.Clear();
        foreach (DoorBehaviors door in _gm.GetAllDoors())
        {
            if (door == null || door.isMainGate) continue;
            PlayerSlotData owner = _gm.GetPlayerByRoomIndex(door.roomIndex);
            bool mine = owner != null && owner.ActorNumber == _gm.LocalActorNumber;
            Color color = owner == null ? UiTheme.Disabled : mine ? UiTheme.Gold : UiTheme.Paper;
            Text t = UiKit.Outlined(UiKit.Label(_root, owner != null ? UiKit.Plain(owner.NickName) : "空房", color, TextAnchor.MiddleLeft));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            RectTransform rt = (RectTransform)t.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(UiKit.TextWidth(t.text) + 2, 16f);
            _entries.Add(new Entry { Door = door, Label = t, Rect = rt });
        }
    }

    private void LateUpdate()
    {
        if (_gm == null) _gm = GameManager.Instance;
        bool active = _gm != null && _gm.gameStart && MenuBackdrop.Mode == BackdropMode.None;
        if (_root.gameObject.activeSelf != active) _root.gameObject.SetActive(active);
        if (!active) return;
        if (_stale) Rebuild();

        NightMask mask = _gm.NightMask;
        bool fromInside = mask != null && mask.RulesActive && mask.ViewerRoom >= 0;
        _alpha = Mathf.MoveTowards(_alpha, fromInside ? 0.35f : _gm.CurrentPhase == GamePhase.night ? 0.75f : 0.95f, Time.deltaTime / 0.35f);
        _group.alpha = _alpha * (_gm.Board != null ? 1f - _gm.Board.Presence : 1f);

        for (int i = 0; i < _entries.Count; i++)
        {
            Entry e = _entries[i];
            if (e.Door == null)
            {
                _stale = true; // 地圖重建後重新對應
                return;
            }
            Vector2 at = WorldUi.Point(e.Door.transform.position + SignEdge);
            bool on = at.x > -140f && at.x < UiRoot.Size.x + 8f && at.y > -16f && at.y < UiRoot.Size.y + 16f;
            if (e.Label.enabled != on) e.Label.enabled = on;
            if (!on) continue;
            e.Rect.anchoredPosition = at;
            Vector2 size = e.Rect.sizeDelta;
            Rect area = new Rect(at.x, at.y - size.y * 0.5f + 2f, size.x, size.y - 4f);
            bool covered = Nameplates.Covers(area) || HudProgress.Area.Overlaps(area);
            e.Show = Mathf.MoveTowards(e.Show, covered ? 0f : 1f, Time.deltaTime / 0.15f);
            e.Label.canvasRenderer.SetAlpha(e.Show);
        }
    }
}
