using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>畫面上方中央的時鐘條：日期、階段、倒數與存活人數（會議時才更新）；最後 10 秒轉紅並滴答作響。</summary>
public class HudClock : MonoBehaviour
{
    public const int Width = 206;
    public const int Height = 28;

    private Image _icon;
    private Text _phase;
    private Text _time;
    private Text _alive;
    private Image _bar;
    private GamePhase _lastPhase = (GamePhase)(-1);
    private int _lastDay = -1;
    private int _lastSecond = -1;
    private int _lastAlive = -1;

    public static HudClock Create(Transform parent)
    {
        Image panel = UiKit.Panel(parent, "panel_hud", "Clock", false);
        HudClock c = panel.gameObject.AddComponent<HudClock>();
        RectTransform rt = UiKit.At((RectTransform)panel.transform, Anchor.Top, 0f, -6f, Width, Height);
        c._icon = UiKit.At(UiKit.Icon(rt, "moon"), Anchor.Left, 8f, 1f, 16f, 16f);
        c._phase = UiKit.At(UiKit.Label(rt, string.Empty, UiTheme.Paper, TextAnchor.MiddleLeft, UiTheme.Body, "Phase"), Anchor.Left, 28f, 1f, 84f, 16f);
        c._time = UiKit.At(UiKit.Label(rt, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleRight, UiTheme.Body, "Time"), Anchor.Left, 108f, 1f, 42f, 16f);
        UiKit.At(UiKit.Solid(rt, UiTheme.WithAlpha(UiTheme.PaperDim, 0.35f), "Split"), Anchor.Left, 157f, 1f, 1f, 14f);
        Image people = UiKit.At(UiKit.Icon(rt, "people", "AliveIcon"), Anchor.Left, 164f, 1f, 16f, 16f);
        people.raycastTarget = true;
        people.gameObject.AddComponent<TooltipTrigger>().Text = "存活人數，開會時更新";
        c._alive = UiKit.At(UiKit.Label(rt, string.Empty, UiTheme.Paper, TextAnchor.MiddleLeft, UiTheme.Body, "Alive"), Anchor.Left, 184f, 1f, 18f, 16f);
        c._bar = UiKit.Solid(rt, UiTheme.Amber, "Remaining");
        UiKit.At(c._bar, Anchor.BottomLeft, 5f, 3f, Width - 10f, 1f);
        return c;
    }

    public static string Format(float seconds)
    {
        int s = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        if (gm.CurrentPhase != _lastPhase || gm.CurrentDay != _lastDay)
        {
            _lastPhase = gm.CurrentPhase;
            _lastDay = gm.CurrentDay;
            _phase.text = GameConfig.GetDayLabel(gm.CurrentDay) + "・" + GameConfig.GetPhaseDisplayName(gm.CurrentPhase);
            UiKit.SetSprite(_icon, WhArt.Icon(PhaseIcon(gm.CurrentPhase)));
        }
        int alive = gm.ShownAliveCount;
        if (alive != _lastAlive)
        {
            _lastAlive = alive;
            _alive.text = alive.ToString();
        }

        float left = gm.RemainingPhaseTime;
        int sec = Mathf.CeilToInt(left);
        bool urgent = sec <= 10 && gm.PhaseDuration > 0f;
        if (sec != _lastSecond)
        {
            _time.text = Format(left);
            if (urgent && sec > 0 && _lastSecond > 0) Sfx.Play(sec <= 5 ? "tick_urgent" : (sec & 1) == 0 ? "tick" : "tock", 0.7f);
            _lastSecond = sec;
        }
        _time.color = !urgent ? (sec <= 30 ? UiTheme.Amber : UiTheme.PaperBright) : Time.unscaledTime % 0.5f < 0.25f ? UiTheme.Danger : UiTheme.PaperBright;
        float k = gm.PhaseDuration > 0f ? Mathf.Clamp01(left / gm.PhaseDuration) : 0f;
        _bar.rectTransform.sizeDelta = new Vector2(Mathf.Round((Width - 10f) * k), 1f);
        _bar.color = urgent ? UiTheme.Danger : UiTheme.Amber;
    }

    public static string PhaseIcon(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.day: return "sun";
            case GamePhase.discussion: return "dusk";
            case GamePhase.vote: return "vote";
            case GamePhase.lastWords: return "candle";
            case GamePhase.gameOver: return "crown";
            default: return "moon";
        }
    }
}

/// <summary>左下角身分卡：頭像、職業、房號與能力次數；點擊可再次查看身分說明。</summary>
public class HudIdentity : MonoBehaviour
{
    private PixelButton _tile;
    private Image _bust;
    private RectTransform _plate;
    private Text _role;
    private Text _info;
    private Image _chargeIcon;
    private Text _charge;
    private string _last;
    private TooltipTrigger _tip;
    private TooltipTrigger _chargeTip;

    /// <summary>身分卡右緣距離畫面左側的寬度。</summary>
    public static float Edge { get; private set; }

    public static HudIdentity Create(Transform parent, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rt = UiKit.At(UiKit.Node(parent, "Identity"), Anchor.BottomLeft, UiTheme.Pad, UiTheme.Pad, 200f, 48f);
        HudIdentity h = rt.gameObject.AddComponent<HudIdentity>();
        Image plate = UiKit.Panel(rt, "panel_hud", "Plate", false);
        h._plate = UiKit.At((RectTransform)plate.transform, Anchor.BottomLeft, 40f, 4f, 140f, 38f);
        h._role = UiKit.At(UiKit.Label(h._plate, string.Empty, UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Body, "Role"), Anchor.TopLeft, 15f, -4f, 150f, 16f);
        h._info = UiKit.At(UiKit.Label(h._plate, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleLeft, UiTheme.Body, "Room"), Anchor.TopLeft, 15f, -19f, 150f, 16f);
        h._chargeIcon = UiKit.Icon(h._plate, "door_break", "ChargeIcon");
        h._chargeIcon.raycastTarget = true;
        h._chargeTip = h._chargeIcon.gameObject.AddComponent<TooltipTrigger>();
        h._charge = UiKit.Label(h._plate, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft, UiTheme.Body, "Charge");
        h._tile = UiKit.Tile(rt, "tile_", onClick, "Btn_Identity");
        UiKit.At(h._tile, Anchor.BottomLeft, 0f, 0f, 48f, 48f);
        h._bust = UiKit.At(UiKit.Img(h._tile.Content, null, "Bust"), Anchor.Bottom, 0f, 4f, 40f, 40f);
        h._tip = h._tile.gameObject.AddComponent<TooltipTrigger>();
        return h;
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        PlayerSlotData me = gm != null ? gm.GetLocalPlayerData() : null;
        if (me == null) return;

        string icon = null, amount = null;
        bool ready = false;
        if (me.IsAlive && me.IsWolf)
        {
            // 破門次數由全狼群共用：每匹狼都看得到剩餘次數，只有領袖能動手
            icon = "door_break";
            ready = !gm.WolfTeamUsedBreakTonight && gm.CurrentPhase == GamePhase.night;
            amount = gm.WolfTeamUsedBreakTonight ? "0" : "1";
        }
        else if (me.IsAlive && me.Career == Careers.hunter)
        {
            HunterBehaviors h = gm.Skill as HunterBehaviors;
            ready = h != null && !h.alreadyUsed;
            icon = "bullet";
            amount = ready ? "1" : "0";
        }
        string key = me.IsAlive + "|" + me.IsWolfLeader + "|" + amount + "|" + ready + "|" + me.IsExiled + "|" + me.Career + "|" + me.RoomIndex + "|" + me.SkinId;
        if (key == _last) return;
        _last = key;

        _bust.sprite = WhArt.Bust(me.SkinId);
        _bust.enabled = true;
        _tile.SetSkin(me.IsAlive ? "tile_" : "tile_dead_");
        _bust.color = me.IsAlive ? Color.white : new Color(0.62f, 0.78f, 0.95f, 0.8f);
        _role.text = !me.IsAlive ? "幽靈" : me.IsWolf ? (me.IsWolfLeader ? "狼人領袖" : "熱沃當狼人") : GameConfig.GetCareerDisplayName(me.Career);
        _role.color = !me.IsAlive ? UiTheme.Ice : me.IsWolf ? UiTheme.Wolf : UiTheme.Gold;
        _info.text = !me.IsAlive ? "生前：" + GameConfig.GetCareerDisplayName(me.Career) : me.IsExiled ? "遭到放逐" : me.RoomNumberDisplay + " 號客房";
        _tip.Text = me.IsAlive ? "查看身分說明" : "已陣亡，只有亡者看得見你";

        int w = Mathf.Max(UiKit.TextWidth(_role.text), UiKit.TextWidth(_info.text));
        bool charge = icon != null;
        _chargeIcon.enabled = charge;
        _charge.enabled = charge;
        if (charge)
        {
            _chargeIcon.sprite = WhArt.Icon(icon);
            _chargeIcon.color = ready ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            _charge.text = "×" + amount;
            _chargeTip.Text = me.Career == Careers.hunter ? "獵槍剩餘的銀彈" : me.IsWolfLeader ? "今晚剩餘破門次數（門前按 B）" : "今晚剩餘破門次數（限領袖使用）";
            _charge.color = ready ? UiTheme.PaperBright : UiTheme.Disabled;
            UiKit.At(_chargeIcon, Anchor.TopLeft, 23f + w, -11f, 16f, 16f);
            UiKit.At(_charge, Anchor.TopLeft, 41f + w, -11f, 24f, 16f);
        }
        _plate.sizeDelta = new Vector2((w + (charge ? 68 : 26)) & ~1, 38f);
        Edge = UiTheme.Pad + _plate.anchoredPosition.x + _plate.sizeDelta.x;
    }
}

/// <summary>右下角職業能力格：只在有主動能力的職業且可能用得到的階段出現。</summary>
public class HudSkill : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private RectTransform _rt;
    private CanvasGroup _group;
    private PixelButton _slot;
    private Image _icon;
    private RectTransform _key;
    private RectTransform _plate;
    private Text _label;
    private Text _hint;
    private RectTransform _chargeBox;
    private Text _charge;
    private Image _glow;
    private string _last;
    private bool _ready;
    private float _alpha;

    /// <summary>技能格左緣距離畫面右側的寬度；沒有顯示時為 0。</summary>
    public static float Edge { get; private set; }

    public static HudSkill Create(Transform parent)
    {
        RectTransform rt = UiKit.At(UiKit.Node(parent, "Skill"), Anchor.BottomRight, -UiTheme.Pad, UiTheme.Pad, 180f, 56f);
        HudSkill s = rt.gameObject.AddComponent<HudSkill>();
        s._rt = rt;
        s._group = UiKit.Group(rt);
        Image plate = UiKit.Panel(rt, "panel_hud", "Plate", false);
        s._plate = UiKit.At((RectTransform)plate.transform, Anchor.BottomRight, -36f, 10f, 120f, 38f);
        s._label = UiKit.At(UiKit.Label(s._plate, string.Empty, UiTheme.Gold, TextAnchor.MiddleRight, UiTheme.Body, "Label"), Anchor.TopRight, -17f, -4f, 140f, 16f);
        s._hint = UiKit.At(UiKit.Label(s._plate, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleRight, UiTheme.Body, "Hint"), Anchor.TopRight, -17f, -19f, 140f, 16f);
        s._glow = UiKit.At(UiKit.Img(rt, WhArt.Ui("glow"), "Glow"), Anchor.BottomRight, 10f, -2f, 64f, 64f);
        s._glow.color = Color.clear;
        s._slot = UiKit.Tile(rt, "skill_", () => GameInput.Press(KeyCode.Space), "Btn_Skill");
        UiKit.At(s._slot, Anchor.BottomRight, 0f, 8f, 44f, 44f);
        s._icon = UiKit.At(UiKit.Img(s._slot.Content, null, "Icon"), Anchor.Center, 0f, 1f, 28f, 28f);
        s._key = UiKit.KeyCap(rt, GameInput.Label(KeyCode.Space));
        UiKit.At(s._key, Anchor.BottomRight, -(44f - s._key.sizeDelta.x) * 0.5f, 0f, s._key.sizeDelta.x, 16f);
        Image badge = UiKit.Img(rt, WhArt.Ui("nameplate_self"), "ChargeBox");
        s._chargeBox = UiKit.At((RectTransform)badge.transform, Anchor.BottomRight, 3f, 40f, 16f, 15f);
        s._charge = UiKit.Fill(UiKit.Label(s._chargeBox, string.Empty, UiTheme.Gold, TextAnchor.MiddleCenter), 0f, 0f, 0f, 1f);
        s._charge.horizontalOverflow = HorizontalWrapMode.Overflow;
        s._group.alpha = 0f;
        return s;
    }

    private static string Art(string icon)
    {
        switch (icon)
        {
            case "claw": return "act_claw";
            case "crosshair": return "act_crosshair";
            case "magnifier": return "act_magnifier";
            case "link": return "act_link";
            default: return "act_claw";
        }
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        CareerSkill skill = gm != null ? gm.Skill : null;
        bool phase = gm != null && (gm.CurrentPhase == GamePhase.night || gm.CurrentPhase == GamePhase.day);
        SkillState st = skill != null ? skill.GetSkill() : default(SkillState);
        bool show = phase && skill != null && !string.IsNullOrEmpty(st.Icon);
        _alpha = Mathf.MoveTowards(_alpha, show ? 1f : 0f, Time.unscaledDeltaTime / UiTheme.Panel);
        _group.alpha = _alpha;
        _group.blocksRaycasts = show;
        Edge = show ? UiTheme.Pad - _plate.anchoredPosition.x + _plate.sizeDelta.x : 0f;
        if (!show) return;

        string key = st.Icon + "|" + st.Label + "|" + st.Hint + "|" + st.Ready + "|" + st.Charges;
        if (key != _last)
        {
            if (st.Ready && !_ready) Sfx.Play("ready", 0.35f);
            _ready = st.Ready;
            _last = key;
            _icon.sprite = WhArt.Get("icons", Art(st.Icon));
            _icon.enabled = true;
            _icon.color = st.Ready ? Color.white : new Color(0.7f, 0.68f, 0.78f, 0.62f);
            _slot.SetSkin(st.Ready ? "skill_ready_" : "skill_normal_");
            _label.text = st.Label;
            _label.color = st.Ready ? UiTheme.Gold : UiTheme.PaperDim;
            _hint.text = UiKit.Ellipsis(st.Hint, 128);
            _hint.color = st.Ready ? UiTheme.PaperBright : UiTheme.Disabled;
            int w = Mathf.Max(UiKit.TextWidth(_label.text), UiKit.TextWidth(_hint.text));
            _plate.sizeDelta = new Vector2((w + 27) & ~1, 38f);
            bool charge = !string.IsNullOrEmpty(st.Charges);
            _chargeBox.gameObject.SetActive(charge);
            _charge.text = st.Charges;
        }
        float pulse = _ready ? 0.22f + 0.16f * Mathf.Round(Mathf.PingPong(Time.unscaledTime * 1.6f, 1f) * 4f) / 4f : 0f;
        _glow.color = UiTheme.WithAlpha(skill is WolfBehaviors || skill is HunterBehaviors ? UiTheme.Danger : UiTheme.Amber, pulse);
    }

    public void OnPointerEnter(PointerEventData eventData) { SkillMarkers.PreviewRange = true; }
    public void OnPointerExit(PointerEventData eventData) { SkillMarkers.PreviewRange = false; }
    private void OnDisable() { SkillMarkers.PreviewRange = false; }
}

/// <summary>互動提示的一列：鍵帽＋動作名稱，可用快捷鍵或滑鼠點擊。</summary>
public class PromptRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private Image _hover;
    private RectTransform _cap;
    private Text _label;
    private KeyCode _key = KeyCode.None;

    public int Width { get; private set; }

    public static PromptRow Create(Transform parent)
    {
        Image hover = UiKit.Solid(parent, Color.clear, "Prompt", true);
        PromptRow r = hover.gameObject.AddComponent<PromptRow>();
        r._hover = hover;
        r._label = UiKit.Label(hover.transform, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft);
        r._label.horizontalOverflow = HorizontalWrapMode.Overflow;
        return r;
    }

    public void Set(InteractionOption option)
    {
        if (_key != option.Key)
        {
            _key = option.Key;
            if (_cap != null) Destroy(_cap.gameObject);
            _cap = UiKit.KeyCap(transform, GameInput.Label(_key));
            UiKit.At(_cap, Anchor.Left, 2f, 0f, _cap.sizeDelta.x, 16f);
            name = "Prompt_" + _key;
        }
        if (_label.text != option.Label) _label.text = option.Label;
        _label.color = option.Danger ? UiTheme.Danger : UiTheme.PaperBright;
        int text = UiKit.TextWidth(option.Label);
        UiKit.At(_label, Anchor.Left, _cap.sizeDelta.x + 7f, 1f, text + 2, 16f);
        Width = Mathf.RoundToInt(_cap.sizeDelta.x) + 7 + text + 5;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hover.color = UiTheme.WithAlpha(UiTheme.Gold, 0.18f);
        UiRoot.SetHandCursor(true);
        Sfx.Play("ui_hover", 0.3f);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hover.color = Color.clear;
        UiRoot.SetHandCursor(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        GameInput.Press(_key);
    }

    private void OnDisable()
    {
        if (_hover == null || _hover.color.a <= 0f) return;
        _hover.color = Color.clear;
        UiRoot.SetHandCursor(false);
    }
}

/// <summary>
/// 物件旁的互動提示：出現在門、電腦或屍體旁邊（不擋住角色），內容與距離、身分、階段一致；
/// 讀條、開啟面板或離開範圍時立即淡出。
/// </summary>
[DefaultExecutionOrder(310)]
public class HudPrompts : MonoBehaviour
{
    private sealed class Box
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public Text Title;
        public string RawTitle;
        public Text Note;
        public readonly List<PromptRow> Rows = new List<PromptRow>();
        public float Alpha;
        public Rect Area;
        public float Shift;
    }

    /// <summary>玩家可能長時間開著的側邊視窗（筆記本、聊天）；提示會避開它們。</summary>
    public static readonly List<RectTransform> Docks = new List<RectTransform>();

    private readonly Box[] _boxes = new Box[3];
    private RectTransform _root;

    public static HudPrompts Create(Transform parent)
    {
        RectTransform rt = UiKit.Fill(UiKit.Node(parent, "Prompts"));
        HudPrompts p = rt.gameObject.AddComponent<HudPrompts>();
        p._root = rt;
        for (int i = 0; i < p._boxes.Length; i++) p._boxes[i] = p.NewBox(i);
        return p;
    }

    private Box NewBox(int index)
    {
        Image panel = UiKit.Panel(_root, "panel_hud", "PromptBox" + index, false);
        Box b = new Box { Root = (RectTransform)panel.transform };
        b.Root.anchorMin = b.Root.anchorMax = b.Root.pivot = Vector2.zero;
        b.Group = UiKit.Group(b.Root);
        b.Title = UiKit.Label(b.Root, string.Empty, UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Body, "Title");
        b.Title.horizontalOverflow = HorizontalWrapMode.Overflow;
        b.Note = UiKit.Label(b.Root, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleRight, UiTheme.Body, "Note");
        b.Note.horizontalOverflow = HorizontalWrapMode.Overflow;
        b.Root.gameObject.SetActive(false);
        return b;
    }

    private void LateUpdate()
    {
        GameManager gm = GameManager.Instance;
        PlayerInteractionController it = gm != null ? gm.Interaction : null;
        if (it == null) return;
        PlayerController me = gm.GetLocalPlayerController();
        bool allowed = me != null && me.CanMoveNow && !gm.PhaseChanging;
        Apply(_boxes[0], it.DoorGroup, allowed);
        Apply(_boxes[1], it.ComputerGroup, allowed);
        Apply(_boxes[2], it.CorpseGroup, allowed);
        for (int i = 1; i < _boxes.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (_boxes[i].Alpha <= 0f || _boxes[j].Alpha <= 0f || !_boxes[i].Area.Overlaps(_boxes[j].Area)) continue;
                Rect a = _boxes[i].Area;
                a.y = _boxes[j].Area.yMin - a.height - 2f;
                if (a.y < 60f) a.y = _boxes[j].Area.yMax + 2f;
                _boxes[i].Area = a;
                _boxes[i].Root.anchoredPosition = a.position;
            }
        }
    }

    private static void Apply(Box b, InteractionGroup g, bool allowed)
    {
        bool show = allowed && g.Active && g.Options.Count > 0;
        b.Alpha = Mathf.MoveTowards(b.Alpha, show ? 1f : 0f, Time.unscaledDeltaTime / UiTheme.Quick);
        if (b.Alpha <= 0f)
        {
            if (b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
            return;
        }
        if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
        b.Group.alpha = b.Alpha;
        b.Group.blocksRaycasts = show;
        if (!show) return;

        while (b.Rows.Count < g.Options.Count) b.Rows.Add(PromptRow.Create(b.Root));
        if (b.RawTitle != g.Title)
        {
            b.RawTitle = g.Title;
            b.Title.text = UiKit.Ellipsis(UiKit.Plain(g.Title), 96);
        }
        if (b.Note.text != g.Note) b.Note.text = g.Note;
        b.Note.color = g.NoteColor;
        int titleW = UiKit.TextWidth(b.Title.text), noteW = UiKit.TextWidth(b.Note.text);
        int w = titleW + (noteW > 0 ? noteW + 12 : 0) + 2;
        for (int i = 0; i < b.Rows.Count; i++)
        {
            bool on = i < g.Options.Count;
            if (b.Rows[i].gameObject.activeSelf != on) b.Rows[i].gameObject.SetActive(on);
            if (!on) continue;
            b.Rows[i].Set(g.Options[i]);
            w = Mathf.Max(w, b.Rows[i].Width);
        }
        w = (w + 17) & ~1;
        int h = 26 + g.Options.Count * 18;
        UiKit.At(b.Title, Anchor.TopLeft, UiTheme.Pad, -5f, titleW + 2, 16f);
        UiKit.At(b.Note, Anchor.TopRight, -UiTheme.Pad, -5f, noteW + 2, 16f);
        for (int i = 0; i < g.Options.Count; i++) UiKit.At(b.Rows[i], Anchor.TopLeft, 7f, -21f - i * 18f, w - 14f, 18f);

        // 位置：物件右側垂直置中；右側放不下時改放左側
        Vector2 p = WorldUi.Point(g.Anchor);
        Vector2 left = WorldUi.Point(g.AnchorLeft);
        bool flip = p.x + w > UiRoot.Size.x - 8f;
        float x = flip ? left.x - w : p.x;
        float y = p.y - Mathf.Round(h * 0.5f);
        if (g.Ceiling.HasValue) y = Mathf.Min(y, WorldUi.Point(g.Ceiling.Value).y - 9f - h);
        y = Mathf.Clamp(y, 62f, UiRoot.Size.y - 42f - h);
        Rect area = AvoidDocks(new Rect(x, y, w, h), flip ? p.x : left.x - w);
        // 名字較長時，站在門前的自己會用名牌把提示輕輕推開，而不是疊在一起
        Rect tag = Nameplates.LocalArea;
        float push = tag.width <= 0f || !tag.Overlaps(area) ? 0f : area.center.x >= tag.center.x ? tag.xMax + 3f - area.x : tag.xMin - 3f - area.xMax;
        b.Shift = b.Alpha < 0.35f ? push : Mathf.MoveTowards(b.Shift, push, Time.unscaledDeltaTime * 240f);
        area.x += Mathf.Round(b.Shift);
        area.x = Mathf.Clamp(area.x, 6f, UiRoot.Size.x - 6f - w);
        b.Area = area;
        b.Root.sizeDelta = area.size;
        b.Root.anchoredPosition = area.position;
    }

    /// <summary>提示被側邊視窗蓋住時：先換到物件另一側，仍重疊就貼著視窗邊緣；左右都開著視窗時改往上移。</summary>
    private static Rect AvoidDocks(Rect box, float otherSide)
    {
        foreach (RectTransform dock in Docks)
        {
            if (dock == null || !dock.gameObject.activeInHierarchy) continue;
            Rect d = UiRoot.LogicalRect(dock);
            if (!d.Overlaps(box)) continue;
            Rect alt = new Rect(otherSide, box.y, box.width, box.height);
            bool fits = otherSide >= 6f && otherSide + box.width <= UiRoot.Size.x - 6f && !d.Overlaps(alt);
            box.x = fits ? otherSide : d.center.x > UiRoot.Size.x * 0.5f ? d.xMin - box.width - 4f : d.xMax + 4f;
        }
        foreach (RectTransform dock in Docks)
        {
            if (dock == null || !dock.gameObject.activeInHierarchy) continue;
            Rect d = UiRoot.LogicalRect(dock);
            if (!d.Overlaps(box)) continue;
            bool above = d.yMax + 4f + box.height <= UiRoot.Size.y - 42f;
            box.y = above ? d.yMax + 4f : Mathf.Max(62f, d.yMin - box.height - 4f);
        }
        return box;
    }
}

/// <summary>讀條：跟隨角色腳下，顯示動作圖示、名稱與進度。</summary>
[DefaultExecutionOrder(310)]
public class HudProgress : MonoBehaviour
{
    private const int Width = 132;

    private RectTransform _rt;
    private CanvasGroup _group;
    private Image _icon;
    private Text _label;
    private PixelBar _bar;
    private float _hideAt = -1f;
    private bool _active;

    /// <summary>目前讀條佔用的範圍（介面座標，未顯示時為空），其他標籤據此讓位。</summary>
    public static Rect Area { get; private set; }

    public static HudProgress Create(Transform parent)
    {
        RectTransform rt = UiKit.Node(parent, "Progress");
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(Width + 18f, 46f);
        HudProgress p = rt.gameObject.AddComponent<HudProgress>();
        UiKit.Fill(UiKit.Panel(rt, "panel_hud", "Plate", false));
        p._rt = rt;
        p._group = UiKit.Group(rt);
        p._group.blocksRaycasts = false;
        p._icon = UiKit.Icon(rt, "lock");
        p._label = UiKit.Outlined(UiKit.Label(rt, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleLeft));
        p._label.horizontalOverflow = HorizontalWrapMode.Overflow;
        p._bar = UiKit.Bar(rt, "bar_amber", "Bar");
        UiKit.At(p._bar, Anchor.Bottom, 0f, 7f, Width, 14f);
        rt.gameObject.SetActive(false);
        return p;
    }

    public void Show(string label, string icon, bool danger)
    {
        _active = true;
        _hideAt = -1f;
        _label.text = UiKit.Ellipsis(UiKit.Plain(label), Width - 20);
        UiKit.SetSprite(_icon, WhArt.Icon(icon));
        int text = UiKit.TextWidth(_label.text);
        int left = -(text + 20) / 2;
        UiKit.At(_icon, Anchor.Top, left + 8, -5f, 16f, 16f);
        UiKit.At(_label, Anchor.Top, left + 20 + text / 2, -5f, text + 2, 16f);
        _bar.SetFill(danger ? "bar_blood" : "bar_amber");
        _bar.Value = 0f;
        _group.alpha = 1f;
        gameObject.SetActive(true);
        Follow();
    }

    public void SetValue(float v)
    {
        _bar.Value = v;
    }

    public void Hide(bool completed)
    {
        if (!_active) return;
        _active = false;
        if (completed) _bar.Value = 1f;
        _hideAt = Time.unscaledTime + (completed ? 0.22f : 0f);
    }

    private void Follow()
    {
        GameManager gm = GameManager.Instance;
        PlayerController me = gm != null ? gm.GetLocalPlayerController() : null;
        if (me == null) return;
        Vector2 p = WorldUi.Point(me.View.Body.position) - new Vector2(0f, 7f);
        p.x = Mathf.Clamp(p.x, _rt.sizeDelta.x * 0.5f + 6f, UiRoot.Size.x - _rt.sizeDelta.x * 0.5f - 6f);
        p.y = Mathf.Max(p.y, 108f);
        _rt.anchoredPosition = p;
        Area = new Rect(p.x - _rt.sizeDelta.x * 0.5f, p.y - _rt.sizeDelta.y, _rt.sizeDelta.x, _rt.sizeDelta.y);
    }

    private void LateUpdate()
    {
        Follow();
        if (_active) return;
        _group.alpha = Mathf.Clamp01(1f - (Time.unscaledTime - _hideAt) / 0.14f);
        if (_group.alpha <= 0f) gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        Area = new Rect();
    }
}

/// <summary>進入新區域時，左上角短暫滑出的小木牌。</summary>
public class HudAreaPlaque : MonoBehaviour
{
    private const float Hold = 2.2f;

    private RectTransform _rt;
    private string _area;
    private CanvasGroup _group;
    private Text _label;
    private float _age = 99f;

    public static HudAreaPlaque Create(Transform parent)
    {
        Image plate = UiKit.Img(parent, WhArt.Ui("plaque"), "AreaPlaque");
        HudAreaPlaque a = plate.gameObject.AddComponent<HudAreaPlaque>();
        a._rt = UiKit.At((RectTransform)plate.transform, Anchor.TopLeft, UiTheme.Pad, -UiTheme.Pad, 90f, 22f);
        a._group = UiKit.Group(plate);
        a._group.alpha = 0f;
        a._group.blocksRaycasts = false;
        UiKit.At(UiKit.Icon(plate.transform, "map"), Anchor.Left, 9f, 1f, 16f, 16f);
        a._label = UiKit.Label(plate.transform, string.Empty, UiTheme.Ribbon, TextAnchor.MiddleLeft);
        a._label.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(a._label, Anchor.Left, 29f, 1f, 80f, 16f);
        return a;
    }

    public void Show(string area)
    {
        if (string.IsNullOrEmpty(area) || (_area == area && _age < Hold)) return;
        _area = area;
        // 視窗較窄、會碰到中央時鐘時，只寫房號；住客名字在門牌上仍看得到
        if (UiTheme.Pad + PlateWidth(area) + UiTheme.Gap > (UiRoot.Size.x - HudClock.Width) * 0.5f) area = area.Split('・')[0];
        _label.text = area;
        _rt.sizeDelta = new Vector2(PlateWidth(area), 22f);
        _age = _age < Hold ? 0.16f : 0f;
    }

    private static int PlateWidth(string text)
    {
        return (UiKit.TextWidth(text) + 41) & ~1;
    }

    private void Update()
    {
        if (_age > Hold + 1f) return;
        _age += Time.unscaledDeltaTime;
        float k = _age < 0.16f ? UiTheme.EaseOut(_age / 0.16f) : _age > Hold ? 1f - (_age - Hold) / 0.25f : 1f;
        _group.alpha = Mathf.Clamp01(k);
        _rt.anchoredPosition = new Vector2(Mathf.Round(UiTheme.Pad - 18f * (1f - Mathf.Clamp01(k))), -UiTheme.Pad);
    }
}

/// <summary>右上角工具按鈕：附未讀數與快捷鍵說明。</summary>
public class HudToolButton
{
    public readonly PixelButton Button;
    private readonly RectTransform _badge;
    private readonly Text _count;
    private readonly TooltipTrigger _tip;

    public HudToolButton(Transform parent, string icon, string tooltip, UnityEngine.Events.UnityAction onClick, string objectName)
    {
        Button = UiKit.IconButton(parent, icon, tooltip, onClick);
        Button.name = objectName;
        _tip = Button.GetComponent<TooltipTrigger>();
        Image badge = UiKit.Img(Button.transform, WhArt.Ui("badge"), "Badge");
        _badge = UiKit.At((RectTransform)badge.transform, Anchor.TopRight, 5f, 5f, 14f, 14f);
        _count = UiKit.Fill(UiKit.Label(_badge, string.Empty, UiTheme.PaperBright, TextAnchor.MiddleCenter), 0f, 0f, 0f, 0f);
        _count.horizontalOverflow = HorizontalWrapMode.Overflow;
        SetBadge(0);
    }

    public string Tooltip { set { _tip.Text = value; } }

    public void SetBadge(int count)
    {
        _badge.gameObject.SetActive(count > 0);
        if (count <= 0) return;
        _count.text = count > 9 ? "9+" : count.ToString();
        _badge.sizeDelta = new Vector2(count > 9 ? 20f : 14f, 14f);
    }
}

/// <summary>嚴寒效果：夜晚身處大門外時，畫面四角逐漸結霜，天亮前最後 30 秒心跳加速。</summary>
public class HudFrost : MonoBehaviour
{
    private readonly Image[] _corners = new Image[4];
    private CanvasGroup _group;
    private RectTransform _warning;
    private CanvasGroup _warningGroup;
    private Text _warningText;
    private int _second = -1;
    private float _room = -1f;
    private float _cold;
    private float _beat;

    public static HudFrost Create(Transform parent)
    {
        RectTransform rt = UiKit.Fill(UiKit.Node(parent, "Frost"));
        HudFrost f = rt.gameObject.AddComponent<HudFrost>();
        f._group = UiKit.Group(rt);
        f._group.blocksRaycasts = false;
        f._group.alpha = 0f;
        Anchor[] anchors = { Anchor.TopLeft, Anchor.TopRight, Anchor.BottomLeft, Anchor.BottomRight };
        for (int i = 0; i < 4; i++)
        {
            Image img = UiKit.Img(rt, WhArt.Fx("frost_corner"), "Corner" + i);
            RectTransform c = UiKit.At((RectTransform)img.transform, anchors[i], 0f, 0f, 96f, 64f);
            c.pivot = new Vector2(0f, 1f);
            c.localScale = new Vector3((i & 1) == 1 ? -1f : 1f, i >= 2 ? -1f : 1f, 1f);
            f._corners[i] = img;
        }
        Image plate = UiKit.Panel(parent, "panel_hud", "ColdWarning", false);
        f._warning = UiKit.At((RectTransform)plate.transform, Anchor.Bottom, 0f, 12f, 248f, 26f);
        UiKit.At(UiKit.Icon(f._warning, "snow"), Anchor.Left, 9f, 1f, 16f, 16f);
        f._warningText = UiKit.At(UiKit.Label(f._warning, string.Empty, UiTheme.Ice, TextAnchor.MiddleLeft), Anchor.Left, 30f, 1f, 210f, 16f);
        f._warningGroup = UiKit.Group(f._warning);
        f._warningGroup.blocksRaycasts = false;
        f._warningGroup.alpha = 0f;
        return f;
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        PlayerController me = gm != null ? gm.GetLocalPlayerController() : null;
        bool cold = me != null && me.IsAlive && me.IsOutsideLodge && gm.CurrentPhase == GamePhase.night && gm.gameStart;
        _cold = Mathf.MoveTowards(_cold, cold ? 1f : 0f, Time.unscaledDeltaTime * (cold ? 0.4f : 1.4f));
        _group.alpha = Mathf.Round(_cold * 10f) / 10f;
        _warningGroup.alpha = _cold;
        LodgeLighting lighting = LodgeLighting.Instance;
        if (!cold)
        {
            if (lighting != null) lighting.SetDanger(0f);
            return;
        }
        float left = gm.RemainingPhaseTime;
        LayoutWarning(left);
        bool last = left <= 30f;
        _warningText.color = last && Time.unscaledTime % 0.6f < 0.3f ? UiTheme.PaperBright : UiTheme.Ice;
        if (lighting != null) lighting.SetDanger(last ? Mathf.Lerp(0.7f, 0.25f, left / 30f) : 0f);
        if (!last) return;
        _beat -= Time.unscaledDeltaTime;
        if (_beat > 0f) return;
        _beat = Mathf.Lerp(0.62f, 1.1f, left / 30f);
        Sfx.Play("heartbeat", 0.7f);
    }

    /// <summary>警告條置中於身分卡與技能格之間；放不下完整句子時改用短句。</summary>
    private void LayoutWarning(float left)
    {
        int second = Mathf.CeilToInt(left);
        float from = HudIdentity.Edge + UiTheme.Gap, to = UiRoot.Size.x - HudSkill.Edge - UiTheme.Gap;
        if (second == _second && _room == from + to) return;
        _second = second;
        _room = from + to;
        string time = HudClock.Format(left), text = "天亮時仍在門外將會凍死　" + time;
        if (UiKit.TextWidth(text) + 42 > to - from) text = "天亮就會凍死　" + time;
        _warningText.text = text;
        float half = Mathf.Round((UiKit.TextWidth(text) + 42) * 0.5f), middle = UiRoot.Size.x * 0.5f;
        _warning.sizeDelta = new Vector2(half * 2f, 26f);
        _warning.anchoredPosition = new Vector2(Mathf.Round(Mathf.Clamp(middle, from + half, to - half) - middle), 12f);
    }
}
