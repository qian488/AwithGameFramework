using System;
using System.Collections.Generic;
using Godot;

internal static class TrunkDuelTheme
{
    public static readonly Color Obsidian = new Color("0c1017");
    public static readonly Color PanelBg = new Color(0.08f, 0.10f, 0.14f, 0.92f);
    public static readonly Color CardBg = new Color(0.11f, 0.14f, 0.19f, 0.95f);
    public static readonly Color Gold = new Color("e6b84c");
    public static readonly Color GoldBright = new Color("ffe082");
    public static readonly Color Bronze = new Color("755b32");
    public static readonly Color Emerald = new Color("238c63");
    public static readonly Color EmeraldBright = new Color("4fdba2");
    public static readonly Color Sapphire = new Color("265b94");
    public static readonly Color SapphireBright = new Color("5cb3ff");
    public static readonly Color Crimson = new Color("9e3838");
    public static readonly Color CrimsonBright = new Color("f06a6a");
    public static readonly Color Cyan = new Color("66e0f0");
    public static readonly Color Ink = new Color("f0ebde");
    public static readonly Color Muted = new Color("a3aeb8");

    private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

    public static Theme CreateTheme()
    {
        var theme = new Theme();
        theme.DefaultFontSize = 14;
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", GoldBright);
        theme.SetColor("font_disabled_color", "Button", new Color(0.48f, 0.52f, 0.56f, 0.72f));

        theme.SetStylebox("normal", "Button", MakeBox(new Color("19202b"), Bronze, 7, 1, 11, 6));
        theme.SetStylebox("hover", "Button", MakeBox(new Color("242f40"), Gold, 7, 2, 11, 6));
        theme.SetStylebox("pressed", "Button", MakeBox(new Color("121720"), GoldBright, 7, 2, 11, 6));
        theme.SetStylebox("disabled", "Button", MakeBox(new Color(0.10f, 0.12f, 0.16f, 0.65f), new Color(0.26f, 0.28f, 0.32f, 0.5f), 7, 1, 11, 6));
        theme.SetStylebox("panel", "PanelContainer", MakeBox(PanelBg, Bronze, 10, 1, 10, 8));
        return theme;
    }

    public static StyleBoxFlat MakeBox(Color fill, Color border, int radius = 8, int borderWidth = 1, int padH = 10, int padV = 6)
    {
        return new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            ShadowColor = new Color(0f, 0f, 0f, 0.36f),
            ShadowSize = 4,
            ShadowOffset = new Vector2(0, 2)
        };
    }

    public static void StyleButton(Button button, Color fill, Color border, Color? textColor = null, int fontSize = 14)
    {
        button.AddThemeFontSizeOverride("font_size", fontSize);
        if (textColor.HasValue)
        {
            button.AddThemeColorOverride("font_color", textColor.Value);
            button.AddThemeColorOverride("font_hover_color", Colors.White);
        }
        button.AddThemeStyleboxOverride("normal", MakeBox(fill, border, 8, 2, 12, 6));
        button.AddThemeStyleboxOverride("hover", MakeBox(fill.Lightened(0.14f), border.Lightened(0.16f), 8, 2, 12, 6));
        button.AddThemeStyleboxOverride("pressed", MakeBox(fill.Darkened(0.12f), border, 8, 2, 12, 6));
        button.AddThemeStyleboxOverride("disabled", MakeBox(new Color(0.10f, 0.12f, 0.16f, 0.65f), new Color(0.26f, 0.28f, 0.32f, 0.5f), 8, 1, 12, 6));
    }

    public static Color StarBorderColor(int stars) => stars switch
    {
        >= 4 => new Color("df8aff"),
        3 => new Color("ffd45c"),
        2 => new Color("cde2f7"),
        _ => new Color("c99259")
    };

    public static Texture2D LoadTexture(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (!Cache.TryGetValue(path, out Texture2D texture))
        {
            texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
            Cache[path] = texture;
        }
        return texture;
    }
}
