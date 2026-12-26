using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>世界座標 → 介面邏輯座標（左下原點、整數像素）。</summary>
public static class WorldUi
{
    public static Vector2 Point(Vector3 world)
    {
        Camera cam = Camera.main;
        if (cam == null) return new Vector2(-999f, -999f);
        Vector3 s = cam.WorldToScreenPoint(world);
        return new Vector2(Mathf.Round(s.x / UiRoot.Scale), Mathf.Round(s.y / UiRoot.Scale));
    }

    public static bool OnScreen(Vector2 p, float margin = 40f)
    {
        return p.x > -margin && p.y > -margin && p.x < UiRoot.Size.x + margin && p.y < UiRoot.Size.y + margin;
    }
}

/// <summary>
/// 場景中所有角色的名牌、對話泡泡與身分現形標籤：
/// - 名字一律取自對局名冊並綁定 ActorNumber，不會顯示預設名或別人的名字。
/// - 以整數像素跟隨角色頭頂，攝影機縮放時尺寸不變；多人重疊時自動往上錯開。
/// - 是否顯示完全依照 EntityVisibility：看不到或看不清的人不會有名牌，也不會有泡泡。
/// </summary>
[DefaultExecutionOrder(300)]
public class Nameplates : UiScreen
{
    private sealed class Plate
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public NameTag Tag;
        public Text Shout;
        public UiSpriteAnim Mic;
        public SpeechBubble Bubble;
        public Vector2 Pos;
        public bool Named;
        public bool Local;
    }

    private readonly Dictionary<int, Plate> _plates = new Dictionary<int, Plate>();
    private static readonly List<Rect> Areas = new List<Rect>();
    private readonly List<Plate> _shown = new List<Plate>();
    private readonly List<int> _stale = new List<int>();
    private readonly List<SpeechBubble> _talking = new List<SpeechBubble>();
    private RectTransform _root;
    private CanvasGroup _group;
    private GameManager _gm;

    /// <summary>自己的名牌目前佔用的範圍（介面座標，未顯示時為空），互動提示據此讓開。</summary>
    public static Rect LocalArea { get; private set; }

    /// <summary>目前有沒有名牌壓在這個範圍上（門楣上的住客名字據此讓位）。</summary>
    public static bool Covers(Rect area)
    {
        for (int i = 0; i < Areas.Count; i++)
        {
            if (Areas[i].Overlaps(area)) return true;
        }
        return false;
    }

    private void Awake()
    {
        _root = NewRoot(UiLayer.Names, "Nameplates");
        _group = UiKit.Group(_root);
        _group.blocksRaycasts = false;
        GameEventBus.OnChatReceived += OnChat;
    }

    protected override void OnDestroy()
    {
        GameEventBus.OnChatReceived -= OnChat;
        base.OnDestroy();
    }

    /// <summary>幽靈以負的 ActorNumber 為鍵，與屍體的名牌互不覆蓋。</summary>
    private Plate Get(int key)
    {
        Plate p;
        if (_plates.TryGetValue(key, out p)) return p;
        p = new Plate { Root = UiKit.Node(_root, "Plate" + key) };
        p.Root.anchorMin = p.Root.anchorMax = Vector2.zero;
        p.Root.pivot = new Vector2(0.5f, 0f);
        p.Root.sizeDelta = Vector2.zero;
        p.Group = UiKit.Group(p.Root);
        p.Tag = NameTag.Create(p.Root);
        ((RectTransform)p.Tag.transform).anchoredPosition = new Vector2(0f, 8f);
        p.Shout = UiKit.Outlined(UiKit.Label(p.Root, string.Empty, UiTheme.Danger, TextAnchor.MiddleCenter));
        p.Shout.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(p.Shout, Anchor.Center, 0f, 26f, 120f, 16f);
        p.Mic = UiSpriteAnim.Create(p.Root, "fx", "emote_voice", 0.14f, "Mic");
        p.Bubble = SpeechBubble.Create(p.Root);
        _plates[key] = p;
        return p;
    }

    private void OnChat(ChatLine line)
    {
        if (_gm == null) return;
        if (line.Channel == ChatChannel.Discussion)
        {
            PlayerController body = _gm.GetPlayerBodyByActor(line.Actor);
            if (body != null && body.IsAlive && body.NameVisible) Get(line.Actor).Bubble.Say(line.Text);
        }
        else if (line.Channel == ChatChannel.Ghost)
        {
            Get(-line.Actor).Bubble.Say(line.Text);
        }
    }

    private void LateUpdate()
    {
        LocalArea = Rect.zero;
        Areas.Clear();
        if (_gm == null) _gm = GameManager.Instance;
        bool active = _gm != null && _gm.gameStart && MenuBackdrop.Mode == BackdropMode.None;
        if (_root.gameObject.activeSelf != active) _root.gameObject.SetActive(active);
        if (!active) return;
        _group.alpha = _gm.Board != null ? 1f - _gm.Board.Presence : 1f; // 會議桌展開時讓開，避免名牌從卡片縫隙透出

        _shown.Clear();
        foreach (PlayerController body in _gm.GetAllPlayerBodies())
        {
            if (body != null) PlaceBody(body);
        }
        foreach (GhostController ghost in _gm.GetAllGhosts())
        {
            if (ghost != null) PlaceGhost(ghost);
        }
        Separate();
        foreach (KeyValuePair<int, Plate> kv in _plates)
        {
            bool on = _shown.Contains(kv.Value);
            if (!on) kv.Value.Root.gameObject.SetActive(false);
            if (!on && !Exists(kv.Key)) _stale.Add(kv.Key);
        }
        foreach (int key in _stale)
        {
            Destroy(_plates[key].Root.gameObject);
            _plates.Remove(key);
        }
        _stale.Clear();
    }

    private bool Exists(int key)
    {
        if (key > 0) return _gm.GetPlayerBodyByActor(key) != null;
        foreach (GhostController g in _gm.GetAllGhosts())
        {
            if (g != null && g.ActorNumber == -key) return true;
        }
        return false;
    }

    private void PlaceBody(PlayerController body)
    {
        bool shout = !string.IsNullOrEmpty(body.TagText) && body.Visibility != EntityVisibility.Hidden;
        if (body.Visibility == EntityVisibility.Hidden || (!body.NameVisible && !shout)) return;
        // 倒地的屍體把名牌放在身體下方，才不會蓋住站在旁邊的人
        Vector2 at = body.View.IsLying
            ? WorldUi.Point(body.View.FootPoint + new Vector3(0f, -4f / WhArt.Ppu, 0f)) - new Vector2(0f, 16f)
            : WorldUi.Point(body.View.HeadPoint) + new Vector2(0f, 3f);
        if (!WorldUi.OnScreen(at)) return;
        // 驗屍讀條就在屍體旁，期間屍體名牌讓位（讀條上已經寫著名字）
        if (body.View.IsLying && HudProgress.Area.Overlaps(new Rect(at.x - 30f, at.y, 60f, 16f))) return;

        Plate p = Get(body.ActorNumber);
        p.Group.alpha = body.View.FadeIn;
        PlayerSlotData data = _gm.GetPlayerDataByActor(body.ActorNumber);
        p.Named = body.NameVisible;
        p.Local = body.IsLocal;
        p.Tag.gameObject.SetActive(p.Named);
        if (p.Named)
        {
            bool packmate = _gm.IsKnownPackmate(data);
            string icon = !body.IsAlive ? "skull" : _gm.IsReconnecting(body.ActorNumber) ? "wifi_off" : packmate ? "paw" : null;
            Color color = !body.IsAlive ? UiTheme.Danger : packmate ? UiTheme.Wolf : body.IsLocal ? UiTheme.Gold : UiTheme.PaperBright;
            p.Tag.Set(body.DisplayName, icon, body.IsLocal && body.IsAlive, color);
        }
        ShowExtras(p, shout ? body.TagText : null, body.TagColor, p.Named && _gm.IsMicVisible(data) && body.IsAlive);
        Commit(p, at);
    }

    private void PlaceGhost(GhostController ghost)
    {
        if (!ghost.VisibleToLocal || ghost.View == null) return;
        Vector2 at = WorldUi.Point(ghost.View.HeadPoint) + new Vector2(0f, 3f);
        if (!WorldUi.OnScreen(at)) return;
        Plate p = Get(-ghost.ActorNumber);
        p.Named = true;
        p.Tag.gameObject.SetActive(true);
        p.Tag.Set(ghost.DisplayName, "ghost", ghost.IsLocal, UiTheme.Ice);
        ShowExtras(p, null, Color.white, _gm.IsMicVisible(_gm.GetPlayerDataByActor(ghost.ActorNumber)));
        Commit(p, at);
    }

    private static void ShowExtras(Plate p, string shout, Color shoutColor, bool mic)
    {
        bool hasShout = !string.IsNullOrEmpty(shout);
        p.Shout.enabled = hasShout;
        if (hasShout)
        {
            p.Shout.text = shout;
            p.Shout.color = shoutColor;
        }
        p.Mic.gameObject.SetActive(mic);
        if (mic) UiKit.At(p.Mic, Anchor.Center, Mathf.Round(p.Tag.Width * 0.5f) + 10f, 9f, 20f, 22f);
        ((RectTransform)p.Bubble.transform).anchoredPosition = new Vector2(0f, hasShout ? 38f : 22f);
    }

    private void Commit(Plate p, Vector2 at)
    {
        p.Pos = at;
        p.Root.gameObject.SetActive(true);
        _shown.Add(p);
    }

    /// <summary>名牌互相重疊時，把較後面的人往上推一行。</summary>
    private void Separate()
    {
        _shown.Sort((a, b) => a.Pos.y.CompareTo(b.Pos.y));
        for (int i = 0; i < _shown.Count; i++)
        {
            Plate p = _shown[i];
            for (int j = 0; j < i && p.Named; j++)
            {
                Plate q = _shown[j];
                if (!q.Named) continue;
                float reach = (p.Tag.Width + q.Tag.Width) * 0.5f + 1f;
                if (Mathf.Abs(p.Pos.x - q.Pos.x) < reach && Mathf.Abs(p.Pos.y - q.Pos.y) < 16f) p.Pos.y = q.Pos.y + 16f;
            }
            p.Root.anchoredPosition = p.Pos;
            if (!p.Named) continue;
            Rect area = new Rect(p.Pos.x - p.Tag.Width * 0.5f, p.Pos.y, p.Tag.Width, 16f);
            Areas.Add(area);
            if (p.Local) LocalArea = area;
        }
        _talking.Clear();
        foreach (Plate p in _shown)
        {
            if (!p.Bubble.Showing) continue;
            p.Bubble.Anchor = p.Pos + ((RectTransform)p.Bubble.transform).anchoredPosition;
            _talking.Add(p.Bubble);
        }
        if (_talking.Count > 0) SpeechBubble.Spread(_talking, 4f, UiRoot.Size.x - 4f);
        for (int i = _shown.Count - 1; i >= 0; i--) _shown[i].Root.SetSiblingIndex(_shown.Count - 1 - i);
    }
}
