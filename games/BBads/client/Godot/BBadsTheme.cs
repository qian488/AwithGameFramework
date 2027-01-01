using System;
using System.Collections.Generic;
using BBads.Domain;
using Godot;

public static class BBadsTheme
{
    public static readonly Color BgDeep = new Color("120f17");
    public static readonly Color PanelDark = new Color(0.10f, 0.08f, 0.12f, 0.90f);
    public static readonly Color PanelCard = new Color(0.14f, 0.11f, 0.16f, 0.94f);
    public static readonly Color PanelInner = new Color(0.08f, 0.07f, 0.10f, 0.88f);
    public static readonly Color Brass = new Color("d9a84e");
    public static readonly Color BrassBright = new Color("f7d07a");
    public static readonly Color BrassDim = new Color("6e552d");
    public static readonly Color Emerald = new Color("2a9d6e");
    public static readonly Color EmeraldBright = new Color("47c991");
    public static readonly Color Crimson = new Color("c94a4a");
    public static readonly Color Ink = new Color("f3eadb");
    public static readonly Color Muted = new Color("b2a69a");
    public static readonly Color Mint = new Color("64e4cf");

    private static readonly Dictionary<string, Texture2D> TextureCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

    public static Theme CreateTheme()
    {
        var theme = new Theme();
        theme.DefaultFontSize = 15;
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", BrassBright);
        theme.SetColor("font_disabled_color", "Button", new Color(0.55f, 0.52f, 0.50f, 0.72f));

        theme.SetStylebox("normal", "Button", MakeBox(new Color("251e2b"), BrassDim, 7, 1, 10, 6));
        theme.SetStylebox("hover", "Button", MakeBox(new Color("33293c"), Brass, 7, 2, 10, 6));
        theme.SetStylebox("pressed", "Button", MakeBox(new Color("1b1520"), BrassBright, 7, 2, 10, 6));
        theme.SetStylebox("disabled", "Button", MakeBox(new Color(0.14f, 0.12f, 0.16f, 0.65f), new Color(0.32f, 0.28f, 0.26f, 0.5f), 7, 1, 10, 6));

        theme.SetStylebox("normal", "OptionButton", MakeBox(new Color("231d29"), BrassDim, 7, 1, 10, 5));
        theme.SetStylebox("hover", "OptionButton", MakeBox(new Color("31273a"), Brass, 7, 1, 10, 5));
        theme.SetStylebox("panel", "PanelContainer", MakeBox(PanelDark, BrassDim, 10, 1, 10, 8));
        return theme;
    }

    public static StyleBoxFlat MakeBox(Color fill, Color border, int radius = 8, int borderWidth = 1, int padH = 10, int padV = 6)
    {
        var box = new StyleBoxFlat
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
            ShadowColor = new Color(0f, 0f, 0f, 0.32f),
            ShadowSize = 4,
            ShadowOffset = new Vector2(0, 2)
        };
        return box;
    }

    public static void StyleActionButton(Button button, Color fill, Color border, Color? textColor = null, int fontSize = 14)
    {
        button.AddThemeFontSizeOverride("font_size", fontSize);
        if (textColor.HasValue)
        {
            button.AddThemeColorOverride("font_color", textColor.Value);
            button.AddThemeColorOverride("font_hover_color", Colors.White);
        }
        button.AddThemeStyleboxOverride("normal", MakeBox(fill, border, 8, 2, 12, 7));
        button.AddThemeStyleboxOverride("hover", MakeBox(fill.Lightened(0.14f), border.Lightened(0.18f), 8, 2, 12, 7));
        button.AddThemeStyleboxOverride("pressed", MakeBox(fill.Darkened(0.12f), border, 8, 2, 12, 7));
        button.AddThemeStyleboxOverride("disabled", MakeBox(new Color(0.15f, 0.13f, 0.17f, 0.65f), new Color(0.32f, 0.28f, 0.26f, 0.55f), 8, 1, 12, 7));
    }

    public static Color RarityColor(int rarity) => rarity switch
    {
        4 => new Color("f7c95c"),
        3 => new Color("b975ff"),
        2 => new Color("47b2ff"),
        _ => new Color("8ba2b5")
    };

    public static string RarityLabel(int rarity) => rarity switch
    {
        4 => "LEGENDARY",
        3 => "EPIC",
        2 => "RARE",
        _ => "COMMON"
    };

    public static Color SynergyColor(BBadsSynergyTag tag) => tag switch
    {
        BBadsSynergyTag.TideCharge => new Color("49d4d4"),
        BBadsSynergyTag.FelineSwarm => new Color("f2a852"),
        BBadsSynergyTag.IronBastion => new Color("92b3cc"),
        BBadsSynergyTag.StormVolley => new Color("74a8ff"),
        BBadsSynergyTag.AlchemistVenom => new Color("79db6b"),
        _ => Muted
    };

    public static string SynergyShort(BBadsSynergyTag tag) => tag switch
    {
        BBadsSynergyTag.TideCharge => "Tide",
        BBadsSynergyTag.FelineSwarm => "Feline",
        BBadsSynergyTag.IronBastion => "Bastion",
        BBadsSynergyTag.StormVolley => "Storm",
        BBadsSynergyTag.AlchemistVenom => "Venom",
        _ => tag.ToString()
    };

    public static Texture2D LoadTexture(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (!TextureCache.TryGetValue(path, out Texture2D texture))
        {
            texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
            TextureCache[path] = texture;
        }
        return texture;
    }

    public static Texture2D GetShopItemIcon(string itemId)
    {
        string path = itemId switch
        {
            "fish_tide" => "res://art/flagship/icon_leviathan_fish.png",
            "cat_stray" => "res://art/flagship/icon_cat_gunner.png",
            "iron_crate" => "res://art/flagship/icon_iron_crate.png",
            "cat_gangster" => "res://art/flagship/icon_cat_gunner.png",
            "venom_flask" => "res://art/flagship/icon_venom_flask.png",
            "fish_koi" => "res://art/flagship/icon_leviathan_fish.png",
            "cat_baseball" => "res://art/flagship/icon_cat_grenadier.png",
            "aegis_bell" => "res://art/flagship/icon_aegis_bell.png",
            "cat_grenade" => "res://art/flagship/icon_cat_grenadier.png",
            "plague_vial" => "res://art/flagship/icon_venom_flask.png",
            "cat_rocket" => "res://art/flagship/icon_cat_grenadier.png",
            "citadel_bulkhead" => "res://art/flagship/icon_iron_crate.png",
            "abyss_leviathan" => "res://art/flagship/icon_leviathan_fish.png",
            "tempest_admiral" => "res://art/flagship/icon_cat_gunner.png",
            "alchemist_sovereign" => "res://art/flagship/icon_aegis_bell.png",
            _ => "res://art/flagship/icon_cat_gunner.png"
        };
        return LoadTexture(path);
    }
}
