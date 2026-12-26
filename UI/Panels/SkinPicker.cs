using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;

/// <summary>外觀選擇：九位旅人的畫像，已被同伴選走的不可再選；其他人更換外觀時即時更新。</summary>
public class SkinPicker : MonoBehaviour
{
    private static SkinPicker _open;

    private RectTransform _window;
    private readonly PixelButton[] _tiles = new PixelButton[WhArt.SkinCount];
    private readonly Text[] _owners = new Text[WhArt.SkinCount];

    public static void Toggle()
    {
        if (_open != null)
        {
            _open.Close();
            return;
        }
        RectTransform host = UiKit.Fill(UiKit.Node(UiRoot.Layer(UiLayer.Panel), "SkinPicker"));
        UiKit.Fill(UiKit.Solid(host, UiTheme.WithAlpha(UiTheme.Ink, 0.5f), "Dim", true));
        _open = host.gameObject.AddComponent<SkinPicker>();
        _open.Build(host);
    }

    public static void Refresh()
    {
        if (_open != null) _open.Repaint();
    }

    public static void CloseIfOpen()
    {
        if (_open != null) _open.Close();
    }

    private void Build(RectTransform host)
    {
        RectTransform body = UiKit.Window(host, "選擇外觀", "people", 268, 292, Close, out _window);
        for (int i = 0; i < WhArt.SkinCount; i++)
        {
            int skin = i + 1;
            PixelButton tile = UiKit.Tile(body, "tile_", () => Pick(skin), "Skin_" + skin);
            UiKit.At(tile, Anchor.Top, (i % 3 - 1) * 78f, -4f - (i / 3) * 82f, 72f, 78f);
            Image bust = UiKit.Img(tile.Content, WhArt.Bust(skin), "Bust");
            UiKit.At(bust, Anchor.Top, 0f, -11f, 40f, 40f);
            _owners[i] = UiKit.Label(tile.Content, string.Empty, UiTheme.PaperDim, TextAnchor.MiddleCenter);
            UiKit.At(_owners[i], Anchor.Bottom, 0f, 5f, 68f, 16f);
            _tiles[i] = tile;
        }
        Repaint();
        EscapeStack.Push(Close);
        PanelMotion.Open(_window);
        Sfx.Play("ui_open", 0.7f);
    }

    private void Repaint()
    {
        int mine = PlayerSkins.Of(PhotonNetwork.LocalPlayer);
        for (int i = 0; i < WhArt.SkinCount; i++)
        {
            int skin = i + 1;
            Player owner = null;
            foreach (Player p in PhotonNetwork.PlayerListOthers)
            {
                if (PlayerSkins.Of(p) == skin) owner = p;
            }
            _tiles[i].Picked = skin == mine;
            _tiles[i].interactable = owner == null;
            UiKit.FitName(_owners[i], owner != null ? PlayerNames.Of(owner) : skin == mine ? "使用中" : "可選擇", 64, _tiles[i]);
            _owners[i].color = skin == mine ? UiTheme.Gold : UiTheme.PaperDim;
        }
    }

    private void Pick(int skin)
    {
        if (PlayerSkins.IsTaken(skin, PhotonNetwork.LocalPlayer)) return;
        PlayerSkins.Choose(skin);
        Repaint();
    }

    private void Close()
    {
        EscapeStack.Remove(Close);
        if (_open != this) return;
        _open = null;
        Sfx.Play("ui_close", 0.7f);
        UiKit.Group(transform).blocksRaycasts = false;
        PanelMotion.Close(_window, false, 0f, -8f, 0.12f, () => Destroy(gameObject));
    }

    private void OnDestroy()
    {
        EscapeStack.Remove(Close);
        if (_open == this) _open = null;
    }
}
