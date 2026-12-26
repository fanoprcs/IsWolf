using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 對局設定面板（等候廳右上角）：計時、山莊地圖、單人測試職業與本局職業配置。
/// 只有房主可以調整，其他人看到同步後的結果；所有設定存於房間屬性。
/// </summary>
public class RoomSettingsUI : MonoBehaviour
{
    private RectTransform _panel;
    private OptionPicker _timing;
    private Text _pace;
    private TooltipTrigger _paceTip;
    private OptionPicker _map;
    private OptionPicker _solo;
    private RectTransform _soloRow;
    private RectTransform _roster;
    private Text _owner;
    private int _rosterKey = -1;

    public RectTransform Panel { get { return _panel; } }

    public void Build(Transform parent)
    {
        Image bg = UiKit.Panel(parent, "panel_wood", "RoomSettings");
        _panel = (RectTransform)bg.transform;
        UiKit.At(UiKit.Icon(_panel, "gear"), Anchor.TopLeft, UiTheme.PanelPad, -11f, 16f, 16f);
        UiKit.At(UiKit.Label(_panel, "對局設定", UiTheme.Gold, TextAnchor.MiddleLeft), Anchor.TopLeft, 34f, -11f, 80f, 16f);
        _owner = UiKit.Label(_panel, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleRight);
        UiKit.At(_owner, Anchor.TopRight, -UiTheme.PanelPad, -11f, 90f, 16f);

        _timing = Row(-30f, "計時", "Picker_Timing", 3, RoomPropKeys.TimingPreset);
        _paceTip = _timing.transform.parent.gameObject.AddComponent<TooltipTrigger>();
        _pace = UiKit.Label(_panel, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleRight, UiTheme.Body, "Pace");
        UiKit.At(_pace, Anchor.TopRight, -UiTheme.PanelPad, -54f, 172f, 16f);
        _map = Row(-73f, "地圖", "Picker_Map", 4, RoomPropKeys.MapLayout);
        _solo = Row(-100f, "身分", "Picker_Solo", 5, RoomPropKeys.SoloRole);
        _soloRow = (RectTransform)_solo.transform.parent;
        _soloRow.gameObject.AddComponent<TooltipTrigger>().Text = "只有一個人時可以指定自己的職業，方便熟悉各種能力。";

        _roster = UiKit.TopBar(UiKit.Node(_panel, "Roster"), UiTheme.PanelPad, UiTheme.PanelPad, -103f, 26f);
        RefreshUI();
    }

    private OptionPicker Row(float y, string label, string pickerName, int count, string key)
    {
        RectTransform row = UiKit.TopBar(UiKit.Node(_panel, "Row_" + label), UiTheme.PanelPad, UiTheme.PanelPad, y, 24f);
        Image hit = row.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        UiKit.At(UiKit.Label(row, label, UiTheme.Paper, TextAnchor.MiddleLeft), Anchor.Left, 0f, 0f, 30f, 16f);
        OptionPicker picker = OptionPicker.Create(row, pickerName, 130, true);
        UiKit.At(picker, Anchor.Right, 0f, 0f, 130f, 24f);
        picker.OnStep = dir => Step(key, count, dir);
        return picker;
    }

    private static int Read(string key, int fallback)
    {
        object v;
        return PhotonNetwork.CurrentRoom != null && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(key, out v) && v is int ? (int)v : fallback;
    }

    private void Step(string key, int count, int dir)
    {
        if (!PhotonNetwork.IsMasterClient || PhotonNetwork.CurrentRoom == null) return;
        int next = (Read(key, 0) + dir + count) % count;
        PhotonNetwork.CurrentRoom.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { key, next } });
    }

    public void RefreshUI()
    {
        if (_panel == null || PhotonNetwork.CurrentRoom == null) return;
        bool host = PhotonNetwork.IsMasterClient;
        int count = PhotonNetwork.CurrentRoom.PlayerCount;
        Careers solo = (Careers)Read(RoomPropKeys.SoloRole, 0);
        _owner.text = host ? "你是房主" : "由房主決定";
        TimingPreset preset = (TimingPreset)Read(RoomPropKeys.TimingPreset, 0);
        PhaseTimingConfig timing = PhaseTimingConfig.FromPreset(preset);
        _timing.SetText(GameConfig.GetTimingPresetLabel(preset));
        _pace.text = GameConfig.GetTimingSummary(preset);
        _paceTip.Text = "投票 " + timing.voteSeconds + " 秒，遺言 " + timing.lastWordsSeconds + " 秒。";
        _map.SetText(GameConfig.GetMapLayoutLabel((MapLayoutMode)Read(RoomPropKeys.MapLayout, 0)));
        _solo.SetText(GameConfig.GetCareerDisplayName(solo));
        _timing.Interactable = host;
        _map.Interactable = host;
        _solo.Interactable = host;
        bool single = count <= 1;
        _soloRow.gameObject.SetActive(single);
        _roster.gameObject.SetActive(!single);
        if (!single) RefreshRoster(count);
    }

    /// <summary>以目前人數計算開局時的職業數量（與實際配置使用同一套規則）。</summary>
    private void RefreshRoster(int count)
    {
        if (_rosterKey == count) return;
        _rosterKey = count;
        UiKit.Clear(_roster);
        int[] number = new int[5];
        foreach (Careers c in GameRules.AllocateCareers(count, 1)) number[(int)c]++;
        Careers[] order = { Careers.wolf, Careers.engineer, Careers.doctor, Careers.hunter, Careers.human };
        string[] icons = { "claw", "link", "magnifier", "crosshair", "people" };
        string[] names = { "狼人", "工程師", "醫生", "獵人", "普通旅人" };
        for (int i = 0; i < order.Length; i++)
        {
            int n = number[(int)order[i]];
            RectTransform cell = UiKit.At(UiKit.Node(_roster, names[i]), Anchor.Left, i * 34f, 0f, 32f, 22f);
            Image hit = cell.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            cell.gameObject.AddComponent<TooltipTrigger>().Text = names[i] + " " + n + " 人";
            Image icon = UiKit.Icon(cell, icons[i]);
            UiKit.At(icon, Anchor.Left, 0f, 0f, 16f, 16f);
            if (n == 0) icon.color = new Color(1f, 1f, 1f, 0.35f);
            UiKit.At(UiKit.Label(cell, n.ToString(), n > 0 ? UiTheme.PaperBright : UiTheme.Disabled, TextAnchor.MiddleLeft), Anchor.Left, 18f, 0f, 14f, 16f);
        }
    }
}
