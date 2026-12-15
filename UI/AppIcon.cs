using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>
/// The app icon: a sculpted keycap with a little sound-wave legend, coloured from a theme. Large sizes sit on a
/// rounded tile in the theme's background colours; small sizes (title bar, tray) are just the keycap, so they stay crisp.
/// </summary>
static class AppIcon
{
    static readonly int[] WindowSizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
    const int MinTileSize = 32; // below this the tile would leave the keycap too small to read

    /// <summary>Draws the icon at one size.</summary>
    public static Bitmap Render(int size, ThemePalette p, bool tile, bool muted = false)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        float u = size / 64f; // design grid: 64 x 64

        Color accent = muted ? Grey(p.Accent) : p.Accent;
        RectangleF key;
        if (tile)
        {
            var t = new RectangleF(2 * u, 2 * u, 60 * u, 60 * u);
            Color top = p.IsDark ? Theme.Mix(p.Surface, Color.White, 0.10f) : Theme.Mix(p.Surface, Color.White, 0.6f);
            Color bottom = p.IsDark ? p.Bg : Theme.Mix(p.Bg, Color.Black, 0.05f);
            using (var path = Theme.RoundRect(t, 14 * u))
            {
                using (var brush = new LinearGradientBrush(t, top, bottom, LinearGradientMode.Vertical)) g.FillPath(brush, path);
                using var pen = new Pen(Color.FromArgb(p.IsDark ? 70 : 110, p.IsDark ? Color.White : p.Border), Math.Max(1, u));
                g.DrawPath(pen, path);
            }
            // soft shadow under the key
            for (int i = 3; i >= 1; i--)
                using (var shadow = new SolidBrush(Color.FromArgb(p.IsDark ? 34 : 18, 0, 0, 0)))
                    g.FillEllipse(shadow, 13 * u - i * u, 47 * u - i * 0.6f * u, 38 * u + 2 * i * u, 9 * u + 1.2f * i * u);
            key = new RectangleF(12 * u, 10 * u, 40 * u, 40 * u);
        }
        else
        {
            key = new RectangleF(3 * u, 4 * u, 58 * u, 57 * u);
        }

        DrawKeycap(g, key, accent, size);

        if (muted)
        {
            using var outline = new Pen(tile ? p.Bg : Color.FromArgb(40, 40, 40), Math.Max(2.5f, 9 * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var slash = new Pen(Color.FromArgb(226, 64, 64), Math.Max(1.6f, 5.5f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var a = new PointF(key.Left + key.Width * 0.12f, key.Bottom - key.Height * 0.12f);
            var b = new PointF(key.Right - key.Width * 0.12f, key.Top + key.Height * 0.12f);
            g.DrawLine(outline, a, b);
            g.DrawLine(slash, a, b);
        }
        return bmp;
    }

    /// <summary>A keycap seen slightly from above: darker skirt and sides, a lighter dished top with the legend.</summary>
    static void DrawKeycap(Graphics g, RectangleF k, Color accent, int size)
    {
        float w = k.Width, h = k.Height;
        Color sideLight = Theme.Mix(accent, Color.Black, 0.18f);
        Color sideDark = Theme.Mix(accent, Color.Black, 0.48f);
        Color faceTop = Theme.Mix(accent, Color.White, 0.42f);
        Color faceBottom = Theme.Mix(accent, Color.White, 0.08f);
        Color ink = Theme.Mix(accent, Color.Black, 0.66f);

        // skirt: the whole key, shaded darker towards the front edge
        using (var path = Theme.RoundRect(k, w * 0.2f))
        using (var brush = new LinearGradientBrush(k, sideLight, sideDark, LinearGradientMode.Vertical))
            g.FillPath(brush, path);

        // top face: inset a little at the top and sides, more at the front, so the front wall shows
        var face = new RectangleF(k.X + w * 0.13f, k.Y + h * 0.05f, w * 0.74f, h * 0.70f);
        using (var path = Theme.RoundRect(face, w * 0.15f))
        {
            using (var brush = new LinearGradientBrush(face, faceTop, faceBottom, LinearGradientMode.Vertical)) g.FillPath(brush, path);
            if (size >= 24)
            {
                // the dish: a soft highlight that makes the top look scooped
                var state = g.Save();
                g.SetClip(path);
                using var dish = new GraphicsPath();
                var d = new RectangleF(face.X - face.Width * 0.1f, face.Y - face.Height * 0.35f, face.Width * 1.2f, face.Height * 0.9f);
                dish.AddEllipse(d);
                using var glow = new PathGradientBrush(dish) { CenterColor = Color.FromArgb(90, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } };
                g.FillPath(glow, dish);
                g.Restore(state);
            }
        }

        // legend: a little waveform
        float[] heights = size >= 32 ? new[] { 0.30f, 0.62f, 0.95f, 0.62f, 0.30f } : new[] { 0.5f, 0.95f, 0.5f };
        float barW = face.Width * (heights.Length == 5 ? 0.085f : 0.13f);
        float gap = barW * (heights.Length == 5 ? 0.75f : 0.7f);
        float total = heights.Length * barW + (heights.Length - 1) * gap;
        float x = face.X + (face.Width - total) / 2, cy = face.Y + face.Height * 0.52f, maxH = face.Height * 0.52f;
        using var inkBrush = new SolidBrush(ink);
        foreach (float hh in heights)
        {
            float bh = Math.Max(barW, maxH * hh);
            using var bar = Theme.RoundRect(new RectangleF(x, cy - bh / 2, barW, bh), barW / 2);
            g.FillPath(inkBrush, bar);
            x += barW + gap;
        }
    }

    static Color Grey(Color c)
    {
        int l = (int)(c.R * 0.3 + c.G * 0.59 + c.B * 0.11);
        l = Math.Clamp((l + 128) / 2, 90, 170);
        return Color.FromArgb(l, l, l);
    }

    // ---------------------------------------------------------------- .ico files

    /// <summary>A multi-size .ico for the theme: keycap-only up to 24 px, on a tile from 32 px.</summary>
    public static byte[] BuildIco(ThemePalette p, bool muted = false, IReadOnlyList<int>? sizes = null, bool? tile = null)
    {
        var frames = (sizes ?? WindowSizes).Select(s =>
        {
            using var bmp = Render(s, p, tile ?? s >= MinTileSize, muted);
            return (Size: s, Data: s >= 256 ? Png(bmp) : Dib(bmp));
        }).ToList();

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)frames.Count);
        int offset = 6 + 16 * frames.Count;
        foreach (var f in frames)
        {
            w.Write((byte)(f.Size >= 256 ? 0 : f.Size)); w.Write((byte)(f.Size >= 256 ? 0 : f.Size));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(f.Data.Length); w.Write(offset);
            offset += f.Data.Length;
        }
        foreach (var f in frames) w.Write(f.Data);
        return ms.ToArray();
    }

    static byte[] Png(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    /// <summary>The classic icon frame: a 32-bit bottom-up DIB (with alpha) followed by an all-clear AND mask.</summary>
    static byte[] Dib(Bitmap bmp)
    {
        int s = bmp.Width, maskRow = (s + 31) / 32 * 4;
        var data = bmp.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[s * s * 4];
        try
        {
            for (int y = 0; y < s; y++) // bottom-up
                Marshal.Copy(data.Scan0 + (s - 1 - y) * data.Stride, pixels, y * s * 4, s * 4);
        }
        finally { bmp.UnlockBits(data); }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(pixels.Length + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        w.Write(pixels);
        w.Write(new byte[maskRow * s]);
        return ms.ToArray();
    }

    /// <summary>The window/taskbar icon for the current theme.</summary>
    public static Icon WindowIcon(ThemePalette p) => new(new MemoryStream(BuildIco(p)));

    /// <summary>The tray icon at the system's small-icon size (keycap only, so it reads at 16 px).</summary>
    public static Icon TrayIcon(ThemePalette p, bool muted)
    {
        var small = SystemInformation.SmallIconSize;
        return new Icon(new MemoryStream(BuildIco(p, muted, new[] { 16, 20, 24, 32, 40, 48 }, tile: false)), small);
    }

    // ---------------------------------------------------------------- shortcut icon

    /// <summary>The themed icon the installer's shortcuts point at; rewritten when the theme changes.</summary>
    public static string ShortcutIconPath => Path.Combine(Installer.DataDir, "AmbientTyper.ico");

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    /// <summary>Writes the shortcut icon for the theme and asks Explorer to refresh icons.</summary>
    public static void WriteShortcutIcon(ThemePalette p, bool refreshExplorer)
    {
        try
        {
            Directory.CreateDirectory(Installer.DataDir);
            File.WriteAllBytes(ShortcutIconPath, BuildIco(p));
            if (refreshExplorer) SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }
}
