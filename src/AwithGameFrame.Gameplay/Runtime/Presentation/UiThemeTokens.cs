using System;
using System.Globalization;

namespace AwithGameFrame.Extensions.Presentation
{
    /// <summary>Engine-independent 8-bit RGBA color value used by UI theme tokens.</summary>
    public readonly struct RgbaColor : IEquatable<RgbaColor>
    {
        /// <summary>Initializes a color from 8-bit RGBA channel values.</summary>
        public RgbaColor(byte r, byte g, byte b, byte a = 255)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        /// <summary>Gets the red channel value [0, 255].</summary>
        public byte R { get; }

        /// <summary>Gets the green channel value [0, 255].</summary>
        public byte G { get; }

        /// <summary>Gets the blue channel value [0, 255].</summary>
        public byte B { get; }

        /// <summary>Gets the alpha channel value [0, 255].</summary>
        public byte A { get; }

        /// <summary>Returns a copy of this color with the specified alpha channel.</summary>
        public RgbaColor WithAlpha(byte alpha) => new RgbaColor(R, G, B, alpha);

        /// <summary>Parses a 6-digit (<c>#RRGGBB</c>) or 8-digit (<c>#RRGGBBAA</c>) hexadecimal color string.</summary>
        public static RgbaColor FromHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
                throw new ArgumentException("Hex color cannot be empty.", nameof(hex));

            ReadOnlySpan<char> raw = hex.AsSpan().Trim();
            if (raw.Length > 0 && raw[0] == '#')
                raw = raw.Slice(1);

            if (raw.Length != 6 && raw.Length != 8)
                throw new FormatException("Hex color must contain 6 (RRGGBB) or 8 (RRGGBBAA) hex digits.");

            byte r = byte.Parse(raw.Slice(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g = byte.Parse(raw.Slice(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b = byte.Parse(raw.Slice(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte a = raw.Length == 8
                ? byte.Parse(raw.Slice(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : (byte)255;
            return new RgbaColor(r, g, b, a);
        }

        /// <inheritdoc />
        public bool Equals(RgbaColor other) => R == other.R && G == other.G && B == other.B && A == other.A;

        /// <inheritdoc />
        public override bool Equals(object obj) => obj is RgbaColor other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = R;
                hash = (hash * 397) ^ G;
                hash = (hash * 397) ^ B;
                hash = (hash * 397) ^ A;
                return hash;
            }
        }

        /// <summary>Compares two <see cref="RgbaColor"/> values for equality.</summary>
        public static bool operator ==(RgbaColor left, RgbaColor right) => left.Equals(right);

        /// <summary>Compares two <see cref="RgbaColor"/> values for inequality.</summary>
        public static bool operator !=(RgbaColor left, RgbaColor right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";
    }

    /// <summary>
    /// Portable UI theme tokens defining palette, interactive states, spacing, and typography sizes
    /// so views across scenes share a consistent visual identity without hard-coding literals.
    /// </summary>
    public sealed class UiThemeTokens
    {
        /// <summary>Initializes a complete set of UI theme tokens.</summary>
        public UiThemeTokens(
            string name,
            RgbaColor canvasBackground,
            RgbaColor panelSurface,
            RgbaColor panelElevated,
            RgbaColor scrimOverlay,
            RgbaColor textPrimary,
            RgbaColor textMuted,
            RgbaColor accent,
            RgbaColor accentHighlight,
            RgbaColor accentSelected,
            RgbaColor accentPressed,
            RgbaColor danger,
            RgbaColor disabled,
            float panelPadding,
            float controlSpacing,
            int titleFontSize,
            int bodyFontSize,
            int captionFontSize)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Theme name cannot be empty.", nameof(name));
            if (float.IsNaN(panelPadding) || panelPadding < 0f) throw new ArgumentOutOfRangeException(nameof(panelPadding));
            if (float.IsNaN(controlSpacing) || controlSpacing < 0f) throw new ArgumentOutOfRangeException(nameof(controlSpacing));
            if (titleFontSize <= 0) throw new ArgumentOutOfRangeException(nameof(titleFontSize));
            if (bodyFontSize <= 0) throw new ArgumentOutOfRangeException(nameof(bodyFontSize));
            if (captionFontSize <= 0) throw new ArgumentOutOfRangeException(nameof(captionFontSize));

            Name = name;
            CanvasBackground = canvasBackground;
            PanelSurface = panelSurface;
            PanelElevated = panelElevated;
            ScrimOverlay = scrimOverlay;
            TextPrimary = textPrimary;
            TextMuted = textMuted;
            Accent = accent;
            AccentHighlight = accentHighlight;
            AccentSelected = accentSelected;
            AccentPressed = accentPressed;
            Danger = danger;
            Disabled = disabled;
            PanelPadding = panelPadding;
            ControlSpacing = controlSpacing;
            TitleFontSize = titleFontSize;
            BodyFontSize = bodyFontSize;
            CaptionFontSize = captionFontSize;
        }

        /// <summary>Gets the theme identifier.</summary>
        public string Name { get; }

        /// <summary>Gets the full-screen backdrop color.</summary>
        public RgbaColor CanvasBackground { get; }

        /// <summary>Gets the default panel/card background color.</summary>
        public RgbaColor PanelSurface { get; }

        /// <summary>Gets the elevated dialog or header background color.</summary>
        public RgbaColor PanelElevated { get; }

        /// <summary>Gets the modal or transition scrim color.</summary>
        public RgbaColor ScrimOverlay { get; }

        /// <summary>Gets the primary foreground ink color.</summary>
        public RgbaColor TextPrimary { get; }

        /// <summary>Gets the secondary/muted ink color.</summary>
        public RgbaColor TextMuted { get; }

        /// <summary>Gets the primary accent color.</summary>
        public RgbaColor Accent { get; }

        /// <summary>Gets the hovered control background color.</summary>
        public RgbaColor AccentHighlight { get; }

        /// <summary>Gets the keyboard/gamepad focused control background color.</summary>
        public RgbaColor AccentSelected { get; }

        /// <summary>Gets the pressed control background color.</summary>
        public RgbaColor AccentPressed { get; }

        /// <summary>Gets the destructive/warning accent color.</summary>
        public RgbaColor Danger { get; }

        /// <summary>Gets the disabled control color.</summary>
        public RgbaColor Disabled { get; }

        /// <summary>Gets the standard inner panel padding in reference UI units.</summary>
        public float PanelPadding { get; }

        /// <summary>Gets the standard spacing between adjacent controls in reference UI units.</summary>
        public float ControlSpacing { get; }

        /// <summary>Gets the primary heading font size.</summary>
        public int TitleFontSize { get; }

        /// <summary>Gets the standard body/button font size.</summary>
        public int BodyFontSize { get; }

        /// <summary>Gets the secondary caption/helper font size.</summary>
        public int CaptionFontSize { get; }

        /// <summary>Creates the built-in high-contrast twilight slate theme.</summary>
        public static UiThemeTokens CreateDefault() => new UiThemeTokens(
            name: "TwilightSlate",
            canvasBackground: new RgbaColor(15, 23, 35, 255),
            panelSurface: new RgbaColor(31, 45, 63, 255),
            panelElevated: new RgbaColor(22, 36, 50, 245),
            scrimOverlay: new RgbaColor(9, 15, 22, 224),
            textPrimary: new RgbaColor(231, 238, 244, 255),
            textMuted: new RgbaColor(160, 184, 203, 255),
            accent: new RgbaColor(140, 225, 186, 255),
            accentHighlight: new RgbaColor(52, 75, 97, 255),
            accentSelected: new RgbaColor(52, 92, 101, 255),
            accentPressed: new RgbaColor(54, 105, 97, 255),
            danger: new RgbaColor(232, 114, 101, 255),
            disabled: new RgbaColor(22, 32, 45, 255),
            panelPadding: 24f,
            controlSpacing: 12f,
            titleFontSize: 32,
            bodyFontSize: 19,
            captionFontSize: 16);
    }
}
