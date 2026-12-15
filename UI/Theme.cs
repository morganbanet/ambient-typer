using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace AmbientTyper;

/// <summary>One look for the settings window: a palette plus the font used for the big title.</summary>
sealed record ThemePalette(
    string Name, string Blurb, bool IsDark,
    Color Bg, Color Surface, Color SurfaceHover, Color Border,
    Color Text, Color Muted, Color Faint,
    Color Accent, Color AccentText, Color Off, Color KeyCap, Color KeyCapDim, Color Warning,
    string[] TitleFonts);

/// <summary>Colours, fonts and drawing helpers for the settings window. Call Apply to switch themes.</summary>
static class Theme
{
    public const string DefaultName = "Cafe";

    public static readonly IReadOnlyList<ThemePalette> All = new[]
    {
        new ThemePalette("Cafe", "Warm latte, cream and espresso", IsDark: false,
            Bg: Color.FromArgb(243, 235, 224), Surface: Color.FromArgb(252, 248, 242), SurfaceHover: Color.FromArgb(247, 239, 228),
            Border: Color.FromArgb(224, 210, 192), Text: Color.FromArgb(54, 37, 28), Muted: Color.FromArgb(120, 97, 80),
            Faint: Color.FromArgb(166, 146, 128), Accent: Color.FromArgb(146, 92, 56), AccentText: Color.FromArgb(255, 247, 238),
            Off: Color.FromArgb(214, 200, 182), KeyCap: Color.FromArgb(240, 230, 217), KeyCapDim: Color.FromArgb(246, 239, 230),
            Warning: Color.FromArgb(176, 96, 32),
            TitleFonts: new[] { "Palatino Linotype", "Georgia", "Segoe UI" }),

        new ThemePalette("Midnight", "Cool charcoal with a teal glow", IsDark: true,
            Bg: Color.FromArgb(18, 20, 24), Surface: Color.FromArgb(28, 31, 37), SurfaceHover: Color.FromArgb(36, 40, 48),
            Border: Color.FromArgb(46, 51, 60), Text: Color.FromArgb(234, 236, 240), Muted: Color.FromArgb(150, 157, 168),
            Faint: Color.FromArgb(95, 102, 114), Accent: Color.FromArgb(43, 186, 166), AccentText: Color.FromArgb(10, 38, 34),
            Off: Color.FromArgb(64, 70, 80), KeyCap: Color.FromArgb(40, 44, 52), KeyCapDim: Color.FromArgb(32, 35, 42),
            Warning: Color.FromArgb(240, 170, 90),
            TitleFonts: new[] { "Segoe UI Variable Display", "Segoe UI" }),

        new ThemePalette("Rustic", "Dark walnut, copper and candlelight", IsDark: true,
            Bg: Color.FromArgb(31, 24, 19), Surface: Color.FromArgb(45, 35, 27), SurfaceHover: Color.FromArgb(57, 44, 34),
            Border: Color.FromArgb(76, 59, 44), Text: Color.FromArgb(242, 230, 210), Muted: Color.FromArgb(190, 166, 136),
            Faint: Color.FromArgb(134, 112, 88), Accent: Color.FromArgb(206, 128, 64), AccentText: Color.FromArgb(38, 20, 8),
            Off: Color.FromArgb(86, 68, 52), KeyCap: Color.FromArgb(63, 49, 37), KeyCapDim: Color.FromArgb(52, 40, 31),
            Warning: Color.FromArgb(232, 192, 102),
            TitleFonts: new[] { "Georgia", "Cambria", "Segoe UI" }),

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

    static readonly string Family = PickFamily("Segoe UI Variable Text", "Segoe UI");
    static readonly Dictionary<string, Font> titleFonts = new();

    public static Font Title
    {
        get
        {
            if (!titleFonts.TryGetValue(Current.Name, out var font))
                titleFonts[Current.Name] = font = new Font(PickFamily(Current.TitleFonts), 20f, FontStyle.Bold);
            return font;
        }
    }

    public static readonly Font Body = new(Family, 9.75f);
    public static readonly Font BodyBold = new(Family, 9.75f, FontStyle.Bold);
    public static readonly Font Small = new(Family, 8.5f);
    public static readonly Font Section = new(Family, 8f, FontStyle.Bold);
    public static readonly Font CardTitle = new(Family, 10.5f, FontStyle.Bold);
    public static readonly Font CardTitleUnderline = new(Family, 10.5f, FontStyle.Bold | FontStyle.Underline);
    public static readonly Font KeyLabel = new(Family, 7f);
    public static readonly Font TabFont = new(Family, 10.5f, FontStyle.Bold);

    /// <summary>The named theme, or the default (Cafe) for unknown names.</summary>
    public static ThemePalette Find(string? name) =>
        All.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? All.First(t => t.Name == DefaultName);

    /// <summary>Switches to the named theme (unknown names fall back to the default). Windows must be rebuilt.</summary>
    public static void Apply(string? name) => Current = Find(name);

    static string PickFamily(params string[] names)
    {
        using var installed = new InstalledFontCollection();
        foreach (string name in names)
            if (installed.Families.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return name;
        return SystemFonts.MessageBoxFont?.FontFamily.Name ?? "Segoe UI";
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        using var path = RoundRect(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void StrokeRound(Graphics g, Color color, RectangleF r, float radius, float width)
    {
        using var path = RoundRect(r, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>A hover/pressed shade: lighter on dark themes, darker on light ones.</summary>
    public static Color Shade(Color c, float t) => Mix(c, IsDark ? Color.White : Color.Black, t);
}
