using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 遊戲操作輸入的唯一入口：
/// - 正在輸入文字時，所有遊戲快捷鍵一律失效（避免打字時誤觸開門、殺人等操作）。
/// - 介面按鈕可用 Press 觸發同一個快捷鍵邏輯，滑鼠與鍵盤永遠走同一條路徑。
/// - MoveOverride 供自動化驗證以真實的移動邏輯操作角色。
/// </summary>
public static class GameInput
{
    public static Vector2? MoveOverride;

    private static KeyCode _pressedKey = KeyCode.None;
    private static int _pressedFrame = -1;

    /// <summary>目前是否正在輸入框中打字。</summary>
    public static bool Typing
    {
        get
        {
            EventSystem es = EventSystem.current;
            GameObject sel = es != null ? es.currentSelectedGameObject : null;
            if (sel == null) return false;
            InputField field = sel.GetComponent<InputField>();
            return field != null && field.isFocused;
        }
    }

    /// <summary>移動方向（長度 0..1）。</summary>
    public static Vector2 Move
    {
        get
        {
            if (MoveOverride.HasValue) return Vector2.ClampMagnitude(MoveOverride.Value, 1f);
            if (Typing) return Vector2.zero;
            float h = 0f, v = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
            return Vector2.ClampMagnitude(new Vector2(h, v), 1f);
        }
    }

    /// <summary>全畫面視窗或轉場進行中（設定、身分揭曉、載入）：遊戲快捷鍵一律暫停。</summary>
    public static bool Blocked
    {
        get
        {
            GameManager gm = GameManager.Instance;
            return Settings.IsOpen || ScreenFx.Covered || LoadingScreen.Visible || (gm != null && gm.Hud != null && gm.Hud.RevealOpen);
        }
    }

    public static bool KeyDown(KeyCode key, bool ignoreBlocked = false)
    {
        if (!ignoreBlocked && Blocked) return false;
        if (_pressedKey == key && Time.frameCount - _pressedFrame <= 1 && Time.frameCount != _pressedFrame)
        {
            _pressedKey = KeyCode.None;
            return true;
        }
        return !Typing && Input.GetKeyDown(key);
    }

    /// <summary>由介面按鈕觸發快捷鍵；下一幀生效一次。</summary>
    public static void Press(KeyCode key)
    {
        _pressedKey = key;
        _pressedFrame = Time.frameCount;
    }

    /// <summary>快捷鍵在介面上的顯示文字。</summary>
    public static string Label(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.Space: return "空白";
            case KeyCode.Escape: return "Esc";
            case KeyCode.Return: return "Enter";
            default: return key.ToString();
        }
    }
}
