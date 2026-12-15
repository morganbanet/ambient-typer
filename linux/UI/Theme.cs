using Avalonia.Media;

namespace AmbientTyper;

/// <summary>One look for the window: a palette plus the fonts used for the big title. Same colours as the Windows app.</summary>
sealed record ThemePalette(
    string Name, string Blurb, bool IsDark,
    Color Bg, Color Surface, Color SurfaceHover, Color Border,
    Color Text, Color Muted, Color Faint,
    Color Accent, Color AccentText, Color Off, Color KeyCap, Color KeyCapDim, Color Warning,
    string TitleFonts);

/// <summary>Colours and fonts for the window. Call Apply to switch themes, then rebuild what's on screen.</summary>
static class Palette
{
    public const string DefaultName = "Cafe";

    static Color C(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    public static readonly IReadOnlyList<ThemePalette> All = new[]
    {
        new ThemePalette("Cafe", "Warm latte, cream and espresso", IsDark: false,
            Bg: C(243, 235, 224), Surface: C(252, 248, 242), SurfaceHover: C(247, 239, 228),
            Border: C(224, 210, 192), Text: C(54, 37, 28), Muted: C(120, 97, 80),
            Faint: C(166, 146, 128), Accent: C(146, 92, 56), AccentText: C(255, 247, 238),
            Off: C(214, 200, 182), KeyCap: C(240, 230, 217), KeyCapDim: C(246, 239, 230),
            Warning: C(176, 96, 32),
            TitleFonts: "Noto Serif, DejaVu Serif, Liberation Serif, Georgia, serif"),

        new ThemePalette("Midnight", "Cool charcoal with a teal glow", IsDark: true,
            Bg: C(18, 20, 24), Surface: C(28, 31, 37), SurfaceHover: C(36, 40, 48),
            Border: C(46, 51, 60), Text: C(234, 236, 240), Muted: C(150, 157, 168),
            Faint: C(95, 102, 114), Accent: C(43, 186, 166), AccentText: C(10, 38, 34),
            Off: C(64, 70, 80), KeyCap: C(40, 44, 52), KeyCapDim: C(32, 35, 42),
            Warning: C(240, 170, 90),
            TitleFonts: BodyFamily),

        new ThemePalette("Rustic", "Dark walnut, copper and candlelight", IsDark: true,
            Bg: C(31, 24, 19), Surface: C(45, 35, 27), SurfaceHover: C(57, 44, 34),
            Border: C(76, 59, 44), Text: C(242, 230, 210), Muted: C(190, 166, 136),
            Faint: C(134, 112, 88), Accent: C(206, 128, 64), AccentText: C(38, 20, 8),
            Off: C(86, 68, 52), KeyCap: C(63, 49, 37), KeyCapDim: C(52, 40, 31),
            Warning: C(232, 192, 102),
            TitleFonts: "Noto Serif, DejaVu Serif, Liberation Serif, Georgia, serif"),
    };

    public static ThemePalette Current { get; private set; } = Find(DefaultName);
    public static bool IsDark => Current.IsDark;

    public static Color Bg => Current.Bg;
    public static Color Surface => Current.Surface;
    public static Color SurfaceHover => Current.SurfaceHover;
    public static Color Border => Current.Border;
    public static Color Text => Current.Text;
    public static Color Muted => Current.Muted;
    public static Color Faint => Current.Faint;
    public static Color Accent => Current.Accent;
    public static Color AccentText => Current.AccentText;
    public static Color Off => Current.Off;
    public static Color KeyCap => Current.KeyCap;
    public static Color KeyCapDim => Current.KeyCapDim;
    public static Color Warning => Current.Warning;

    /// <summary>
    /// Body text: Inter, bundled with the app. (Ubuntu's own font is a variable font, which Avalonia draws at one
    /// weight only, so bold text would look regular.)
    /// </summary>
    public const string BodyFamily = "fonts:Inter#Inter";
    public static readonly FontFamily Body = new(BodyFamily);
    public static FontFamily Title => new(Current.TitleFonts);

    // Sizes in device-independent pixels (the Windows app's point sizes x 4/3).
    public const double BodySize = 13, SmallSize = 11.5, SectionSize = 10.5, CardTitleSize = 14, TabSize = 14, TitleSize = 27, KeySize = 9.5;

    public static IBrush B(Color c) => new SolidColorBrush(c);

    /// <summary>The named theme, or the default (Cafe) for unknown names.</summary>
    public static ThemePalette Find(string? name) =>
        All.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? All.First(t => t.Name == DefaultName);

    /// <summary>Switches to the named theme (unknown names fall back to the default).</summary>
    public static void Apply(string? name) => Current = Find(name);

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>A hover/pressed shade: lighter on dark themes, darker on light ones.</summary>
    public static Color Shade(Color c, double t) => Mix(c, IsDark ? Colors.White : Colors.Black, t);

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), c.R, c.G, c.B);
}

/// <summary>The default theme's name, for the shared Settings.cs (which refers to Theme.DefaultName).</summary>
static class Theme
{
    public const string DefaultName = Palette.DefaultName;
}
