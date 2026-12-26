using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 場景切換流程：離開時先遮蔽再載入，新場景的介面建置完成後才呼叫 Ready 揭開。
/// </summary>
public static class SceneFlow
{
    public const string Title = "StartScene";
    public const string Lobby = "LobbyScene";
    public const string Room = "RoomScene";
    public const string Match = "MapScene";

    public static bool Busy { get; private set; }

    /// <summary>抵達下一個場景後要告訴玩家的說明（例如為何被帶回大廳）。</summary>
    public static string Notice { get; set; }

    public static string Active
    {
        get { return SceneManager.GetActiveScene().name; }
    }

    public static void Load(string scene)
    {
        if (Busy) return;
        Busy = true;
        if (LoadingScreen.Visible || ScreenFx.Covered)
        {
            SceneManager.LoadScene(scene);
            return;
        }
        ScreenFx.Cover(Wipe.Dissolve, 0.24f, () => SceneManager.LoadScene(scene));
    }

    /// <summary>新場景畫面就緒。</summary>
    public static void Ready()
    {
        Busy = false;
        LoadingScreen.Hide(Wipe.Snow, ShowNotice);
    }

    private static void ShowNotice()
    {
        if (string.IsNullOrEmpty(Notice)) return;
        GameEventBus.RaiseToast(Notice, UiTheme.Amber);
        Notice = null;
    }
}
