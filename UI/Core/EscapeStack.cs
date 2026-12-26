using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Esc 鍵的統一行為：永遠關閉最上層的面板；沒有面板時才開啟設定選單。</summary>
public static class EscapeStack
{
    private static readonly List<Action> Stack = new List<Action>();

    public static bool Any { get { return Stack.Count > 0; } }

    public static void Push(Action close)
    {
        Stack.Remove(close);
        Stack.Add(close);
    }

    public static void Remove(Action close)
    {
        Stack.Remove(close);
    }

    public static bool CloseTop()
    {
        if (Stack.Count == 0) return false;
        Action top = Stack[Stack.Count - 1];
        Stack.RemoveAt(Stack.Count - 1);
        top();
        return true;
    }

    public static void Clear()
    {
        Stack.Clear();
    }
}

/// <summary>監聽 Esc（掛在 UiRoot）。正在輸入文字時，第一下 Esc 只會結束輸入。</summary>
public class EscapeListener : MonoBehaviour
{
    private bool _wasTyping;

    private void LateUpdate()
    {
        bool typing = GameInput.Typing;
        if (Input.GetKeyDown(KeyCode.Escape) && !typing && !_wasTyping) Handle();
        _wasTyping = typing;
    }

    public static void Handle()
    {
        if (LoadingScreen.Visible || ConnectionGuard.Recovering) return;
        if (EscapeStack.CloseTop()) return;
        Settings.Open();
    }
}
