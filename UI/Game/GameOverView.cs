using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 結局：旅人勝利為破曉、狼人勝利為血月。所有玩家依陣營列隊亮相，公布真實身分與下場；
/// 房主可帶大家回到等候廳再來一局。
/// </summary>
public class GameOverView : MonoBehaviour
{
    private RectTransform _root;
    /// <summary>全員亮相時腳底的高度：名條四行文字的上緣。</summary>
    private const float FootLine = 75f;

    private RectTransform _titleBlock;
    private Image _wait;
    private PixelButton _again;

    public static GameOverView Open(RectTransform root, VictoryResult result)
    {
        GameOverView v = root.gameObject.AddComponent<GameOverView>();
        v._root = root;
        v.Build(result);
        return v;
    }

    private static string Fate(PlayerSlotData p)
    {
        if (p.IsAlive) return "存活";
        switch (p.CauseOfDeath)
        {
            case DeathCause.WolfKill: return "遭獵殺";
            case DeathCause.HunterShot: return "中彈身亡";
            case DeathCause.ExileFreeze: return "凍死";
            case DeathCause.Disconnect: return "已離線";
            default: return "死亡";
        }
    }

    private static string ShortRole(PlayerSlotData p)
    {
        switch (p.Career)
        {
            case Careers.wolf: return p.IsWolfLeader ? "狼人領袖" : "狼人";
            case Careers.engineer: return "工程師";
            case Careers.doctor: return "醫生";
            case Careers.hunter: return "獵人";
            default: return "旅人";
        }
    }

    private void Build(VictoryResult result)
    {
        GameManager gm = GameManager.Instance;
        bool wolves = result.Winner == Faction.Werewolves;
        MenuBackdrop.Set(wolves ? BackdropMode.Blood : BackdropMode.Dawn, true);
        ToastLayer.Clear();
        PlayerSlotData me = gm.GetLocalPlayerData();
        bool won = me != null && me.IsWolf == wolves;

        // ---------- 標題 ----------
        Vector2Int size = UiRoot.Size;
        _titleBlock = UiKit.At(UiKit.Node(_root, "TitleBlock"), Anchor.TopLeft, Mathf.Max(18f, Mathf.Round(size.x * 0.05f)), -14f, 360f, 92f);
        UiKit.At(UiKit.Img(_titleBlock, WhArt.RoleEmblem(wolves ? Careers.wolf : Careers.human, wolves), "Emblem"), Anchor.TopLeft, 0f, 0f, 48f, 48f);
        Text title = UiKit.Outlined(UiKit.Label(_titleBlock, wolves ? "狼人勝利" : "旅人勝利", wolves ? UiTheme.Danger : UiTheme.Gold, TextAnchor.MiddleLeft, UiTheme.Hero, "Title"));
        title.horizontalOverflow = HorizontalWrapMode.Overflow;
        UiKit.At(title, Anchor.TopLeft, 58f, -3f, 260f, 42f);
        // 說明文字放在深色底板上：破曉的天空很亮，小字只靠描邊不夠清楚
        int rw = (int)Mathf.Min(size.x * 0.6f, 360f);
        Image plate = UiKit.Panel(_titleBlock, "panel_hud", "ReasonPlate", false);
        Text reason = UiKit.Label(plate.transform, string.Empty, UiTheme.PaperBright);
        int rh = UiKit.Flow(reason, UiKit.BreakAtPunctuation(result.Reason, rw), rw);
        Text mine = UiKit.Label(plate.transform, won ? "你的陣營獲得了勝利。" : "你的陣營落敗了。", won ? UiTheme.Good : UiTheme.Danger);
        int pw = UiKit.TextWidth(mine.text);
        foreach (string line in reason.text.Split('\n')) pw = Mathf.Max(pw, UiKit.TextWidth(line));
        UiKit.At(reason, Anchor.TopLeft, 9f, -6f, rw, rh);
        UiKit.At(mine, Anchor.TopLeft, 9f, -8f - rh, 300f, 16f);
        UiKit.At(plate, Anchor.TopLeft, 0f, -53f, (pw + 21) & ~1, rh + 30f);

        // ---------- 全員亮相 ----------
        List<PlayerSlotData> order = new List<PlayerSlotData>(gm.GetAllPlayers());
        order.Sort((a, b) =>
        {
            bool wa = a.IsWolf == wolves, wb = b.IsWolf == wolves;
            if (wa != wb) return wa ? -1 : 1;
            return a.SlotIndex.CompareTo(b.SlotIndex);
        });
        Image strip = UiKit.Panel(_root, "panel_hud", "RosterStrip", false);
        UiKit.BottomBar(strip, 6f, 6f, 38f, 71f);
        int n = Mathf.Max(1, order.Count);
        int col = Mathf.Min(78, (size.x - 20) / n);
        float x0 = Mathf.Round(size.x * 0.5f - n * col * 0.5f);
        for (int i = 0; i < order.Count; i++) StartCoroutine(Present(order[i], x0 + i * col, col, wolves, 0.35f + i * 0.09f, order[i] == me));
        // 勝負兩方之間的分界
        int winners = order.FindAll(p => p.IsWolf == wolves).Count;
        if (winners > 0 && winners < order.Count) UiKit.At(UiKit.Solid(_root, UiTheme.WithAlpha(UiTheme.Gold, 0.5f), "Split"), Anchor.BottomLeft, x0 + winners * col, 44f, 1f, 59f);

        // ---------- 後續 ----------
        PixelButton leave = UiKit.Button(_root, ButtonStyle.Secondary, "返回大廳", "exit", () =>
            ConfirmDialog.Ask("離開這場對局？", "將離開目前的房間並回到登記櫃檯。", "離開", "exit", ButtonStyle.Danger, gm.RequestReturnToLobby), "Btn_ReturnToLobby");
        UiKit.At(leave, Anchor.BottomRight, -10f, 7f, 112f, 26f);
        _again = UiKit.Button(_root, ButtonStyle.Primary, "再來一局", "refresh", gm.RequestPlayAgain, "Btn_PlayAgain");
        _again.ClickSound = "ui_confirm";
        UiKit.At(_again, Anchor.Bottom, 0f, 6f, 150f, 28f);
        const string waiting = "等待房主決定是否再來一局…";
        _wait = UiKit.Panel(_root, "panel_hud", "Waiting", false);
        UiKit.At(_wait, Anchor.Bottom, 0f, 8f, (UiKit.TextWidth(waiting) + 25) & ~1, 24f);
        UiKit.Fill(UiKit.Label(_wait.transform, waiting, UiTheme.Paper, TextAnchor.MiddleCenter));

        PanelMotion.Open(_titleBlock, 0f, 14f, 0.4f);
        Sfx.Play(wolves ? "result_wolf" : "result_human", 0.9f);
        if (MusicPlayer.Instance != null) MusicPlayer.Instance.Duck(0.55f, 0.6f);
        Update();
    }

    private IEnumerator Present(PlayerSlotData p, float x, int col, bool wolvesWon, float delay, bool self)
    {
        bool winner = p.IsWolf == wolvesWon;
        RectTransform cell = UiKit.At(UiKit.Node(_root, "Result_" + p.SlotIndex), Anchor.BottomLeft, x, 38f, col, 139f);
        CanvasGroup group = UiKit.Group(cell);
        group.alpha = 0f;

        UiCharacter fig = UiCharacter.Create(cell, p.SkinId);
        RectTransform frt = (RectTransform)fig.transform;
        frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0f);
        frt.anchoredPosition = new Vector2(0f, FootLine);
        if (!p.IsAlive)
        {
            fig.Tint = new Color(0.74f, 0.82f, 0.95f, 0.86f);
            UiKit.At(UiKit.Icon(cell, p.CauseOfDeath == DeathCause.ExileFreeze ? "snow" : p.CauseOfDeath == DeathCause.Disconnect ? "wifi_off" : "skull", "FateIcon"), Anchor.Bottom, 0f, FootLine + 54f, 16f, 16f);
        }
        else if (winner) UiKit.At(UiKit.Icon(cell, "crown", "FateIcon"), Anchor.Bottom, 0f, FootLine + 54f, 16f, 16f);

        Color nameColor = self ? UiTheme.Gold : UiTheme.PaperBright;
        UiKit.Fill(UiKit.Solid(cell, Color.clear, "Hover", true));
        UiKit.FitName(Row(cell, nameColor, 51f, col), p.NickName, col - 2, cell);
        Row(cell, UiTheme.PaperDim, 36f, col).text = p.RoomNumberDisplay + " 號房";
        Row(cell, p.IsWolf ? UiTheme.Wolf : UiTheme.Traveler, 21f, col).text = ShortRole(p);
        Row(cell, p.IsAlive ? UiTheme.Good : UiTheme.PaperDim, 6f, col).text = Fate(p);

        yield return new WaitForSecondsRealtime(delay);
        Sfx.Play("spawn", 0.25f, 0.9f + 0.03f * p.SlotIndex);
        bool wolfForm = p.IsWolf && wolvesWon;
        if (!wolfForm) fig.Play(winner ? "victory_down" : "defeat_down");
        for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
        {
            float k = UiTheme.EaseOut(t / 0.2f);
            group.alpha = k;
            frt.anchoredPosition = new Vector2(0f, FootLine + Mathf.Round(10f * (1f - k)));
            yield return null;
        }
        group.alpha = 1f;
        frt.anchoredPosition = new Vector2(0f, FootLine);
        if (!wolfForm) yield break;
        // 勝利的狼人不再需要偽裝
        yield return new WaitForSecondsRealtime(0.8f);
        Sprite[] smoke = WhArt.Frames("fx", "puff_dark");
        Image img = UiKit.Img(cell, smoke[0], "Smoke");
        RectTransform srt = (RectTransform)img.transform;
        srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f);
        srt.anchoredPosition = new Vector2(0f, FootLine + 28f);
        for (int i = 0; i < smoke.Length; i++)
        {
            img.sprite = smoke[i];
            if (i == 3) fig.SetWolfForm(true, "wolf_howl_down");
            yield return new WaitForSecondsRealtime(0.055f);
        }
        Destroy(img.gameObject);
        yield return new WaitForSecondsRealtime(1.6f);
        fig.Play("wolf_idle_down");
    }

    private static Text Row(RectTransform cell, Color color, float y, int col)
    {
        Text t = UiKit.Label(cell, string.Empty, color, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return UiKit.At(t, Anchor.Bottom, 0f, y, col, 16f);
    }

    private void Update()
    {
        if (_again == null) return;
        bool master = PhotonNetwork.IsMasterClient;
        if (_again.gameObject.activeSelf != master) _again.gameObject.SetActive(master);
        if (_wait.gameObject.activeSelf == master) _wait.gameObject.SetActive(!master);
    }
}
