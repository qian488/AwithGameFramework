using System;
using AwithGameFrame.Extensions.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>Converts engine-independent <see cref="UiThemeTokens"/> into Unity uGUI colors and control blocks.</summary>
    public static class UnityUiThemeExtensions
    {
        /// <summary>Converts an <see cref="RgbaColor"/> into a Unity <see cref="Color32"/>.</summary>
        public static Color32 ToColor32(this RgbaColor color) => new Color32(color.R, color.G, color.B, color.A);

        /// <summary>Converts an <see cref="RgbaColor"/> into a Unity <see cref="Color"/>.</summary>
        public static Color ToColor(this RgbaColor color) => (Color)color.ToColor32();

        /// <summary>Creates a uGUI <see cref="ColorBlock"/> matching the interactive states of <paramref name="theme"/>.</summary>
        public static ColorBlock ToButtonColorBlock(this UiThemeTokens theme, float fadeDuration = 0.08f)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            return new ColorBlock
            {
                normalColor = theme.PanelSurface.ToColor32(),
                highlightedColor = theme.AccentHighlight.ToColor32(),
                selectedColor = theme.AccentSelected.ToColor32(),
                pressedColor = theme.AccentPressed.ToColor32(),
                disabledColor = theme.Disabled.ToColor32(),
                colorMultiplier = 1f,
                fadeDuration = fadeDuration
            };
        }
    }
}
