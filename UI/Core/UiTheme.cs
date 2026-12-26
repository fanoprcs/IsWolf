using UnityEngine;

/// <summary>按鈕材質與層級：Primary 主要行動、Secondary 一般、Danger 不可逆／攻擊、Teal 系統與連線、Paper 紙面上的次要操作。</summary>
public enum ButtonStyle
{
    Primary,
    Secondary,
    Danger,
    Teal,
    Paper
}

/// <summary>
/// 咆哮山莊設計代幣（Design Tokens）：顏色、字級、間距與動畫時間的唯一來源。
/// 任何介面都不得自行寫死色碼或時間，一律引用此處，確保整款遊戲只有一種視覺語言。
/// </summary>
public static class UiTheme
{
    // ---------- 背景 ----------
    /// <summary>全遊戲最深色：攝影機底色、轉場遮罩（取代純黑）。</summary>
    public static readonly Color Ink = Hex("15101f");
    public static readonly Color Night = Hex("231a33");

    // ---------- 深色面板上的文字 ----------
    public static readonly Color Paper = Hex("eedfbd");
    public static readonly Color PaperBright = Hex("fbf4de");
    public static readonly Color PaperDim = Hex("b3a28c");
    public static readonly Color Gold = Hex("ffd98a");
    public static readonly Color Ribbon = Hex("fff4c8");
    public static readonly Color Disabled = Hex("7b7488");
    public static readonly Color Placeholder = Hex("8b7f96");

    // ---------- 紙張上的文字 ----------
    public static readonly Color InkText = Hex("3a2a3a");
    public static readonly Color InkTitle = Hex("5a3335");
    public static readonly Color InkSoft = Hex("8b6e5e");
    public static readonly Color InkDanger = Hex("a8242e");
    public static readonly Color InkGood = Hex("2f6f62");

    // ---------- 狀態色 ----------
    public static readonly Color Amber = Hex("f2b452");
    public static readonly Color Danger = Hex("f2675c");
    public static readonly Color Good = Hex("a4d67c");
    public static readonly Color Ice = Hex("9fd0ee");
    public static readonly Color Teal = Hex("74d3bb");

    // ---------- 陣營 ----------
    public static readonly Color Wolf = Hex("f2675c");
    public static readonly Color Traveler = Hex("9fd0ee");

    // ---------- 字級（俐方體原生 12 px，僅使用整數倍） ----------
    public const int Body = 12;
    public const int Title = 24;
    public const int Hero = 36;
    /// <summary>行距：12 px 字配 16 px 行高。</summary>
    public const float LineSpacing = 16f / 14f;

    // ---------- 間距（4 px 網格） ----------
    public const int Gap = 4;
    public const int Pad = 8;
    public const int PanelPad = 14;
    public const int ButtonHeight = 26;
    public const int IconSize = 16;

    // ---------- 動畫時間（秒） ----------
    public const float Quick = 0.10f;   // hover、按下
    public const float Panel = 0.16f;   // 面板開關、提示
    public const float Screen = 0.30f;  // 畫面轉場
    public const float ToastSeconds = 4.2f;

    /// <summary>按鈕文字色：淺色材質配深色字，其餘配亮色字。</summary>
    public static Color ButtonText(ButtonStyle style)
    {
        return style == ButtonStyle.Primary || style == ButtonStyle.Paper ? Hex("3b1c22") : PaperBright;
    }

    /// <summary>停用狀態的文字色：在灰階材質上仍保持可讀，只降低存在感。</summary>
    public static Color DisabledText(ButtonStyle style)
    {
        return style == ButtonStyle.Primary || style == ButtonStyle.Paper ? Hex("37314a") : Hex("9089a0");
    }

    public static string ButtonSprite(ButtonStyle style)
    {
        switch (style)
        {
            case ButtonStyle.Primary: return "btn_primary_";
            case ButtonStyle.Danger: return "btn_danger_";
            case ButtonStyle.Teal: return "btn_teal_";
            case ButtonStyle.Paper: return "btn_paper_";
            default: return "btn_secondary_";
        }
    }

    public static Color Hex(string rgb)
    {
        Color c;
        ColorUtility.TryParseHtmlString("#" + rgb, out c);
        return c;
    }

    public static Color WithAlpha(Color c, float a)
    {
        return new Color(c.r, c.g, c.b, a);
    }

    public static string Tag(Color c, string text)
    {
        return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + text + "</color>";
    }

    // ---------- Easing ----------
    public static float EaseOut(float t) { return 1f - (1f - t) * (1f - t) * (1f - t); }
    public static float EaseIn(float t) { return t * t; }
    public static float EaseInOut(float t) { return t * t * (3f - 2f * t); }
}
