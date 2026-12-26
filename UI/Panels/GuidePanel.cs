using UnityEngine;
using UnityEngine.UI;

/// <summary>遊戲說明：目標、一日流程、身分、門與大門。內容與實際規則一致，主選單與對局中皆可開啟。</summary>
public static class GuidePanel
{
    private static readonly string[] Tabs = { "目標", "流程", "身分", "門與鎖" };

    private static RectTransform _host;
    private static RectTransform _window;
    private static RectTransform _page;
    private static PixelButton[] _tabs;

    public static void Open()
    {
        if (_host != null) return;
        _host = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Modal), "Guide"));
        UiKit.Fill(UiKit.Solid(_host, UiTheme.WithAlpha(UiTheme.Ink, 0.6f), "Dim", true));
        RectTransform body = UiKit.Window(_host, "山莊指南", "help", 468, 306, Close, out _window);
        _tabs = new PixelButton[Tabs.Length];
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            PixelButton tab = UiKit.Tile(body, "tab_", () => Show(index), "Guide_" + Tabs[i]);
            UiKit.At(tab, Anchor.TopLeft, 6f + i * 78f, -10f, 74f, 24f);
            UiKit.Fill(UiKit.Label(tab.Content, Tabs[i], UiTheme.Paper, TextAnchor.MiddleCenter), 0f, 2f, 0f, 2f);
            _tabs[i] = tab;
        }
        Image paper = UiKit.Panel(body, "panel_paper", "Paper", false);
        _page = UiKit.Fill((RectTransform)paper.transform, 0f, 32f, 0f, 0f);
        Show(0);
        EscapeStack.Push(Close);
        PanelMotion.Open(_window);
        Sfx.Play("ui_page", 0.8f);
    }

    private static void Close()
    {
        EscapeStack.Remove(Close);
        if (_host == null) return;
        RectTransform host = _host;
        RectTransform window = _window;
        _host = null;
        UiKit.Group(host).blocksRaycasts = false;
        Sfx.Play("ui_close", 0.7f);
        PanelMotion.Close(window, false, 0f, -8f, 0.12f, () => Object.Destroy(host.gameObject));
    }

    /// <summary>換場時直接收掉，不播動畫與音效。</summary>
    public static void Dismiss()
    {
        if (_host == null) return;
        EscapeStack.Remove(Close);
        Object.Destroy(_host.gameObject);
        _host = null;
    }

    private static void Show(int index)
    {
        for (int i = 0; i < _tabs.Length; i++) _tabs[i].Picked = i == index;
        UiKit.Clear(_page);
        Sfx.Play("ui_page", 0.5f);
        switch (index)
        {
            case 0: BuildGoal(); break;
            case 1: BuildFlow(); break;
            case 2: BuildRoles(); break;
            default: BuildDoors(); break;
        }
    }

    private static float Heading(float y, string icon, string title)
    {
        UiKit.At(UiKit.Icon(_page, icon), Anchor.TopLeft, UiTheme.PanelPad, y, 16f, 16f);
        UiKit.At(UiKit.Label(_page, title, UiTheme.InkTitle, TextAnchor.MiddleLeft), Anchor.TopLeft, 36f, y, 360f, 16f);
        Image rule = UiKit.Img(_page, WhArt.Ui("rule_paper"), "Rule");
        UiKit.At(rule, Anchor.TopLeft, UiTheme.PanelPad, y - 19f, 408f, 2f);
        return y - 26f;
    }

    private static float Para(float y, string text)
    {
        Text t = UiKit.Label(_page, text, UiTheme.InkText);
        int h = UiKit.Flow(t, 404f);
        UiKit.At(t, Anchor.TopLeft, 16f, y, 404f, h);
        return y - h - 8f;
    }

    private static void BuildGoal()
    {
        float y = Heading(-12f, "home", "風雪封山，五天後道路才會開通");
        y = Para(y, "一群旅人被困在咆哮山莊，其中混進了披著人皮的狼。白天一起找線索、開會、投票；夜裡鎖好房門，別讓狼靠近。");
        y = Heading(y - 2f, "sun", "旅人獲勝");
        y = Para(y, "放逐或擊倒所有狼人；或是撐到第五天白天，而且旅人比狼人多。");
        y = Heading(y - 2f, "claw", "狼人獲勝");
        Para(y, "只要存活的狼人數量不少於旅人，山莊就是狼群的了。");
    }

    private static void BuildFlow()
    {
        string[,] rows =
        {
            { "moon", "夜晚", "所有人回到自己的客房並自動上鎖。狼人可以獵殺，工程師、獵人與醫生可以使用能力。" },
            { "sun", "白天", "大門開啟，自由搜查屍體、爪痕與房間。天亮時仍在門外的人會凍死。" },
            { "chat", "討論", "全員回到會議桌，公布死訊，以文字或語音交換線索；存活人數此時才更新。過半數同意可提前投票。" },
            { "vote", "投票", "選出要放逐的人，也可以棄票。最高票平手則無人放逐。" },
            { "snow", "遺言", "被放逐者留下最後的話，隨後獨自被關在大門外過夜。" }
        };
        float y = -12f;
        for (int i = 0; i < rows.GetLength(0); i++)
        {
            UiKit.At(UiKit.Icon(_page, rows[i, 0]), Anchor.TopLeft, UiTheme.PanelPad, y, 16f, 16f);
            UiKit.At(UiKit.Label(_page, rows[i, 1], UiTheme.InkTitle, TextAnchor.MiddleLeft), Anchor.TopLeft, 36f, y, 40f, 16f);
            Text t = UiKit.Label(_page, rows[i, 2], UiTheme.InkText);
            UiKit.At(t, Anchor.TopLeft, 78f, y - 1f, 344f, UiKit.Flow(t, 344f));
            y -= 42f;
        }
    }

    private static readonly Careers[] RoleOrder = { Careers.wolf, Careers.wolf, Careers.engineer, Careers.doctor, Careers.hunter, Careers.human };

    private static void BuildRoles()
    {
        PixelButton[] tiles = new PixelButton[6];
        Text title = UiKit.Label(_page, string.Empty, UiTheme.InkTitle);
        UiKit.At(title, Anchor.TopLeft, 196f, -16f, 230f, 16f);
        UiKit.At(UiKit.Img(_page, WhArt.Ui("rule_paper"), "Rule"), Anchor.TopLeft, 196f, -34f, 226f, 2f);
        Text body = UiKit.Label(_page, string.Empty, UiTheme.InkText);
        UiKit.At(body, Anchor.TopLeft, 196f, -42f, 226f, 150f);
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            bool leader = i == 0;
            tiles[i] = UiKit.Tile(_page, "tile_", () => ShowRole(tiles, title, body, index), "Role_" + i);
            UiKit.At(tiles[i], Anchor.TopLeft, 12f + (i % 3) * 58f, -14f - (i / 3) * 62f, 56f, 58f);
            UiKit.At(UiKit.Img(tiles[i].Content, WhArt.RoleEmblem(RoleOrder[i], leader), "Emblem"), Anchor.Center, 0f, 0f, 48f, 48f);
        }
        ShowRole(tiles, title, body, 0);
    }

    private static void ShowRole(PixelButton[] tiles, Text title, Text body, int index)
    {
        for (int i = 0; i < tiles.Length; i++) tiles[i].Picked = i == index;
        bool leader = index == 0;
        Careers c = RoleOrder[index];
        string text = GameConfig.GetCareerDescription(c, leader);
        int cut = text.IndexOf('】');
        title.text = leader ? "狼人領袖" : GameConfig.GetCareerDisplayName(c);
        title.color = c == Careers.wolf ? UiTheme.InkDanger : UiTheme.InkTitle;
        UiKit.Flow(body, cut >= 0 ? text.Substring(cut + 1) : text, 226f);
    }

    private static void BuildDoors()
    {
        float y = Heading(-12f, "door_close", "客房門");
        y = Para(y, "只能從房內上鎖與解鎖。門外的人可以敲門，房內會知道敲門者的名字。從房內往外看，走廊上的人只是一道黑影。");
        y = Heading(y - 2f, "home", "山莊大門");
        y = Para(y, "入夜自動上鎖。狼人以外的人都能解鎖，營救被關在門外的人；狼人只能破門。");
        y = Heading(y - 2f, "door_break", "破門");
        Para(y, "狼人領袖每晚一次，全狼群共用。被破壞的門會留下爪痕，但仍然可以重新關上並上鎖。");
    }
}
