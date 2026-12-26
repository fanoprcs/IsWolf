using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 遺言：被放逐者獨自站在山莊外的雪地裡，左側是逐字寫下的遺書。
/// 只有被放逐者可以發言；亡者可在同一處使用幽靈頻道，其他人看不到。
/// </summary>
public class LastWordsView : MonoBehaviour
{
    private RectTransform _root;
    private RectTransform _letter;
    private ChatBox _chat;
    private Text _ribbon;
    private UiCharacter _figure;
    private SpeechBubble _bubble;
    private PlayerSlotData _exiled;
    private float _talkUntil;
    private int _lastSecond = -1;

    public static LastWordsView Open(RectTransform root, PlayerSlotData exiled, bool isLocal)
    {
        LastWordsView v = root.gameObject.AddComponent<LastWordsView>();
        v._root = root;
        v._exiled = exiled;
        v.Build(isLocal);
        return v;
    }

    private void Build(bool isLocal)
    {
        GameManager gm = GameManager.Instance;
        MenuBackdrop.Set(BackdropMode.Title, true);
        string who = _exiled != null ? UiKit.Plain(_exiled.NickName) : "放逐者";

        if (_exiled != null)
        {
            _figure = UiCharacter.Create(MenuBackdrop.Foreground, _exiled.SkinId, "Exiled");
            // 視窗很小時背景會被裁切，確保角色仍站在畫面內
            MenuBackdrop.Place(_figure, 500f, Mathf.Min(392f, MenuBackdrop.VisibleArea.yMax - 12f));
            _figure.Play("cold_down");
            _bubble = SpeechBubble.Create(_figure.transform);
            ((RectTransform)_bubble.transform).anchoredPosition = new Vector2(0f, 60f);
        }

        Vector2Int size = UiRoot.Size;
        float w = Mathf.Clamp(Mathf.Round(size.x * 0.44f), 236f, 330f);
        float h = Mathf.Min(size.y - 112f, 226f);
        float x = Mathf.Max(14f, Mathf.Round(size.x * 0.045f));
        Image paper = UiKit.Panel(_root, "panel_paper", "Letter");
        _letter = UiKit.At((RectTransform)paper.transform, Anchor.Left, x, -4f, w, h);

        Image ribbon;
        _ribbon = UiKit.Ribbon(_letter, "遺言", 176f, out ribbon);
        UiKit.At(ribbon, Anchor.Top, 0f, 18f, 176f, 28f);

        if (_exiled != null) UiKit.At(UiKit.Img(_letter, WhArt.Bust(_exiled.SkinId), "Bust"), Anchor.TopLeft, 12f, -14f, 40f, 40f);
        UiKit.At(UiKit.Label(_letter, UiKit.Ellipsis(who, (int)w - 100), UiTheme.InkTitle, TextAnchor.MiddleLeft), Anchor.TopLeft, 56f, -19f, w - 94f, 16f);
        UiKit.At(UiKit.Label(_letter, "被眾人放逐，將獨自面對風雪", UiTheme.InkSoft, TextAnchor.MiddleLeft), Anchor.TopLeft, 56f, -36f, w - 62f, 16f);
        UiKit.TopBar(UiKit.Img(_letter, WhArt.Ui("rule_paper"), "Rule"), 12f, 12f, -57f, 2f);
        UiKit.At(UiKit.Img(_letter, WhArt.Ui("seal"), "Seal"), Anchor.TopRight, 6f, 6f, 24f, 24f);

        bool dead = gm != null && !gm.isPlayerAlive;
        _chat = ChatBox.Create(_letter, "LastWords", isLocal ? "留下你的遺言，按 Enter 送出" : dead ? "亡者低語（只有亡者看得見）" : "只有被放逐者可以發言", GameManager.MaxChatLength, true);
        UiKit.Fill(_chat, 12f, 62f, 11f, 12f);
        _chat.EmptyHint = isLocal ? "這是你最後的發言機會。" : "風聲之中，等待對方開口……";
        _chat.InputEnabled = isLocal || dead;
        _chat.OnSend = text =>
        {
            if (GameManager.Instance != null) GameManager.Instance.SendDiscussionChat(text);
        };
        if (isLocal) _chat.Focus();

        if (gm != null && gm.CanEndLastWords)
        {
            PixelButton end = UiKit.Button(_root, isLocal ? ButtonStyle.Danger : ButtonStyle.Secondary, isLocal ? "說完了，走入風雪" : "結束遺言（房主）", "snow", gm.RequestEndLastWords, "Btn_EndLastWords");
            UiKit.At(end, Anchor.Left, x, -4f - h * 0.5f - 18f, isLocal ? 164f : 158f, 26f);
        }
        PanelMotion.Open(_letter, -20f, 0f, 0.28f);
        GameEventBus.OnChatReceived += OnChat;
    }

    private void OnChat(ChatLine line)
    {
        if (line.Channel == ChatChannel.Ghost)
        {
            _chat.AddMessage(line.Sender + "（亡者）", line.Text, UiTheme.InkSoft);
            return;
        }
        if (line.Channel != ChatChannel.Discussion) return;
        _chat.AddMessage(line.Sender, line.Text, UiTheme.InkDanger);
        if (_exiled == null || line.Actor != _exiled.ActorNumber || _figure == null) return;
        _bubble.Say(line.Text);
        _figure.Play("talk_down");
        _talkUntil = Time.unscaledTime + 1.6f + line.Text.Length * 0.05f;
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return;
        if (_bubble != null) _bubble.transform.localScale = new Vector3(1f / MenuBackdrop.PixelRatio, 1f / MenuBackdrop.PixelRatio, 1f);
        if (_figure != null && _talkUntil > 0f && Time.unscaledTime > _talkUntil)
        {
            _talkUntil = 0f;
            _figure.Play("cold_down");
        }
        int sec = Mathf.CeilToInt(gm.RemainingPhaseTime);
        if (sec == _lastSecond) return;
        _lastSecond = sec;
        _ribbon.text = "遺言　" + HudClock.Format(sec);
        if (sec <= 10 && sec > 0) Sfx.Play("tick", 0.5f);
    }

    /// <summary>收起畫面並還原對局場景。</summary>
    public void Close()
    {
        if (MenuBackdrop.Mode == BackdropMode.Title) MenuBackdrop.Set(BackdropMode.None, true);
        if (_root != null) Destroy(_root.gameObject);
    }

    private void OnDestroy()
    {
        GameEventBus.OnChatReceived -= OnChat;
    }
}
