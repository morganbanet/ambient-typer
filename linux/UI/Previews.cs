using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AmbientTyper;

/// <summary>Shared glow bookkeeping: parts light up while held and fade out over ~350 ms after release.</summary>
abstract class GlowingControl : Control
{
    protected readonly Dictionary<string, float> Glow = new();
    readonly HashSet<string> held = new();
    readonly DispatcherTimer anim = new() { Interval = TimeSpan.FromMilliseconds(16) };
    long lastTick;
    SoundPack? pack;

    protected GlowingControl() => anim.Tick += (_, _) => Animate();

    public SoundPack? Pack
    {
        get => pack;
        set { pack = value; InvalidateVisual(); }
    }

    protected void Light(string part, bool down, bool pulse = false)
    {
        if (down && !pulse) held.Add(part); else held.Remove(part);
        if (down) Glow[part] = 1f;
        if (!anim.IsEnabled) { lastTick = Environment.TickCount64; anim.Start(); }
        InvalidateVisual();
    }

    void Animate()
    {
        long now = Environment.TickCount64;
        float dt = (now - lastTick) / 1000f;
        lastTick = now;
        foreach (var part in Glow.Keys.ToList())
        {
            if (held.Contains(part)) continue;
            float v = Glow[part] - dt / 0.35f;
            if (v <= 0) Glow.Remove(part); else Glow[part] = v;
        }
        if (Glow.Count == 0) anim.Stop();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        anim.Stop();
        base.OnDetachedFromVisualTree(e);
    }
}

/// <summary>
/// A small drawing of the main keyboard block. Keys light up as they're pressed anywhere on the system while the
/// window is open. For per-key packs, keys with their own recorded sound get a dot.
/// </summary>
sealed class KeyboardPreview : GlowingControl
{
    record Key(string Code, string Label, double X, double Y, double W);

    const double UnitsWide = 15, Rows = 5;
    static readonly List<Key> Keys = BuildLayout();

    public void Press(string code) => Light(code, true);
    public void Release(string code) => Light(code, false);

    public override void Render(DrawingContext g)
    {
        double unit = Math.Min(Bounds.Width / UnitsWide, Bounds.Height / Rows);
        double ox = (Bounds.Width - unit * UnitsWide) / 2, oy = (Bounds.Height - unit * Rows) / 2;
        double gap = Math.Max(2, unit * 0.1);
        bool perKey = Pack is { PerKey.Count: > 0 };

        foreach (var key in Keys)
        {
            var r = new Rect(ox + key.X * unit + gap / 2, oy + key.Y * unit + gap / 2, key.W * unit - gap, unit - gap);
            bool own = perKey && Pack!.PerKey.ContainsKey(key.Code);
            Color cap = perKey && !own ? Palette.KeyCapDim : Palette.KeyCap;
            float lit = Glow.GetValueOrDefault(key.Code);
            if (lit > 0) cap = Palette.Mix(cap, Palette.Accent, lit);
            double radius = unit * 0.16;
            g.DrawRectangle(Palette.B(cap), null, r, radius, radius);

            Color text = lit > 0.5f ? Palette.AccentText : perKey && !own ? Palette.Faint : Palette.Muted;
            if (key.Label.Length > 0 && unit > 14)
                Ui.DrawText(g, key.Label, Math.Min(Palette.KeySize, unit * 0.36), text, r.Center, align: TextAlignment.Center);

            if (own)
            {
                double d = Math.Max(3, unit * 0.13);
                g.DrawEllipse(Palette.B(lit > 0.5f ? Palette.AccentText : Palette.Accent), null,
                    new Rect(r.Right - d - unit * 0.1, r.Bottom - d - unit * 0.1, d, d));
            }
        }
    }

    static List<Key> BuildLayout()
    {
        var keys = new List<Key>();
        void Row(int y, params (string code, string label, double w)[] row)
        {
            double x = 0;
            foreach (var (code, label, w) in row) { keys.Add(new Key(code, label, x, y, w)); x += w; }
        }
        static (string, string, double) K(string code, string label, double w = 1) => (code, label, w);
        static (string, string, double)[] Letters(string s) => s.Select(c => K("Key" + c, c.ToString())).ToArray();

        Row(0, new[] { K("Backquote", "`") }
            .Concat("1234567890".Select(c => K("Digit" + c, c.ToString())))
            .Concat(new[] { K("Minus", "-"), K("Equal", "="), K("Backspace", "⌫", 2) }).ToArray());
        Row(1, new[] { K("Tab", "Tab", 1.5) }.Concat(Letters("QWERTYUIOP"))
            .Concat(new[] { K("BracketLeft", "["), K("BracketRight", "]"), K("Backslash", "\\", 1.5) }).ToArray());
        Row(2, new[] { K("CapsLock", "Caps", 1.75) }.Concat(Letters("ASDFGHJKL"))
            .Concat(new[] { K("Semicolon", ";"), K("Quote", "'"), K("Enter", "Enter", 2.25) }).ToArray());
        Row(3, new[] { K("ShiftLeft", "Shift", 2.25) }.Concat(Letters("ZXCVBNM"))
            .Concat(new[] { K("Comma", ","), K("Period", "."), K("Slash", "/"), K("ShiftRight", "Shift", 2.75) }).ToArray());
        Row(4, K("ControlLeft", "Ctrl", 1.25), K("MetaLeft", "Super", 1.25), K("AltLeft", "Alt", 1.25), K("Space", "", 6.25),
            K("AltRight", "Alt", 1.25), K("MetaRight", "Super", 1.25), K("ContextMenu", "Menu", 1.25), K("ControlRight", "Ctrl", 1.25));
        return keys;
    }
}

/// <summary>A drawing of a mouse whose buttons and wheel light up as you click and scroll anywhere.</summary>
sealed class MousePreview : GlowingControl
{
    int wheelDirection = 1;

    public void Activity(string code, bool down)
    {
        if (code.StartsWith("MouseWheel", StringComparison.Ordinal))
        {
            wheelDirection = code == "MouseWheelUp" ? 1 : -1;
            Light("Wheel", true, pulse: true);
        }
        else Light(code, down);
    }

    bool HasOwnSound(string part) => Pack is { PerKey.Count: > 0 } p &&
        (part == "Wheel" ? p.PerKey.ContainsKey("MouseWheelUp") || p.PerKey.ContainsKey("MouseWheelDown") : p.PerKey.ContainsKey(part));

    Color PartColor(string part, Color normal)
    {
        float lit = Glow.GetValueOrDefault(part);
        return lit > 0 ? Palette.Mix(normal, Palette.Accent, lit) : normal;
    }

    public override void Render(DrawingContext g)
    {
        double h = Math.Min(Bounds.Height - 8, 200), w = h * 0.62;
        var body = new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h);
        double split = body.Y + body.Height * 0.42;
        var bodyGeometry = new RectangleGeometry(body, w / 2, w / 2);

        g.DrawGeometry(Palette.B(Palette.KeyCapDim), null, bodyGeometry);
        using (g.PushGeometryClip(bodyGeometry))
        {
            g.FillRectangle(Palette.B(PartColor("MouseLeft", Palette.KeyCap)), new Rect(body.X, body.Y, body.Width / 2, split - body.Y));
            g.FillRectangle(Palette.B(PartColor("MouseRight", Palette.KeyCap)), new Rect(body.X + body.Width / 2, body.Y, body.Width / 2, split - body.Y));
        }
        var gap = new Pen(Palette.B(Palette.Surface), 2.5);
        g.DrawLine(gap, new Point(body.X + body.Width / 2, body.Y), new Point(body.X + body.Width / 2, split));
        g.DrawLine(gap, new Point(body.X, split), new Point(body.Right, split));

        // scroll wheel (also the middle button)
        var wheel = new Rect(body.X + body.Width / 2 - 7, body.Y + body.Height * 0.12, 14, body.Height * 0.2);
        Color wheelColor = PartColor("Wheel", PartColor("MouseMiddle", Palette.Off));
        g.DrawRectangle(Palette.B(wheelColor), null, wheel, 7, 7);
        var ridge = new Pen(Palette.B(Palette.Mix(wheelColor, Palette.Surface, 0.45)), 1);
        for (int i = 1; i < 5; i++)
        {
            double y = wheel.Y + wheel.Height * i / 5;
            g.DrawLine(ridge, new Point(wheel.X + 3, y), new Point(wheel.Right - 3, y));
        }

        // scroll direction arrow while the wheel glows
        float wl = Glow.GetValueOrDefault("Wheel");
        if (wl > 0)
        {
            double ax = body.Right + 14, ay = wheel.Y + wheel.Height / 2, sz = 7;
            var pts = wheelDirection > 0
                ? new[] { new Point(ax, ay - sz), new Point(ax - sz, ay + sz / 2), new Point(ax + sz, ay + sz / 2) }
                : new[] { new Point(ax, ay + sz), new Point(ax - sz, ay - sz / 2), new Point(ax + sz, ay - sz / 2) };
            g.DrawGeometry(Palette.B(Palette.WithAlpha(Palette.Accent, wl)), null, new PolylineGeometry(pts, true));
        }

        // side buttons (back / forward) on the left edge
        double sx = body.X - 3, sw = 6, sh = body.Height * 0.09;
        g.DrawRectangle(Palette.B(PartColor("Mouse5", Palette.Off)), null, new Rect(sx, split + 10, sw, sh), 3, 3);
        g.DrawRectangle(Palette.B(PartColor("Mouse4", Palette.Off)), null, new Rect(sx, split + 14 + sh, sw, sh), 3, 3);

        // dots for buttons with their own recorded sound
        void Dot(string part, double x, double y)
        {
            if (!HasOwnSound(part)) return;
            g.DrawEllipse(Palette.B(Glow.GetValueOrDefault(part) > 0.5f ? Palette.AccentText : Palette.Accent), null, new Point(x, y), 3, 3);
        }
        Dot("MouseLeft", body.X + body.Width * 0.22, split - 12);
        Dot("MouseRight", body.X + body.Width * 0.78, split - 12);
        Dot("Wheel", wheel.X + wheel.Width / 2, wheel.Bottom + 9);
    }
}

/// <summary>A miniature of the window in one theme, for the Appearance picker.</summary>
sealed class ThemeThumbnail : Control
{
    readonly ThemePalette p;

    public ThemeThumbnail(ThemePalette palette)
    {
        p = palette;
        Height = 96;
    }

    public override void Render(DrawingContext g)
    {
        var r = new Rect(Bounds.Size);
        g.DrawRectangle(new SolidColorBrush(p.Bg), new Pen(new SolidColorBrush(p.Border), 1), r.Deflate(0.5), 8, 8);
        double x = 12, w = r.Width - 24;

        // title, subtitle and the on switch
        g.DrawRectangle(new SolidColorBrush(p.Text), null, new Rect(x, 12, w * 0.38, 6), 3, 3);
        g.DrawRectangle(new SolidColorBrush(p.Muted), null, new Rect(x, 24, w * 0.55, 3), 1.5, 1.5);
        var sw = new Rect(x + w - 22, 10, 22, 11);
        g.DrawRectangle(new SolidColorBrush(p.Accent), null, sw, 5.5, 5.5);
        g.DrawEllipse(new SolidColorBrush(p.IsDark ? p.Text : p.Surface), null, new Rect(sw.Right - 10, sw.Y + 1.5, 8, 8));

        // three pack cards, the middle one selected
        double cw = (w - 12) / 3;
        for (int i = 0; i < 3; i++)
        {
            var card = new Rect(x + i * (cw + 6), 36, cw, 28);
            bool sel = i == 1;
            g.DrawRectangle(new SolidColorBrush(p.Surface), new Pen(new SolidColorBrush(sel ? p.Accent : p.Border), sel ? 1.5 : 1), card, 4, 4);
            g.DrawRectangle(new SolidColorBrush(sel ? p.Accent : p.Faint), null, new Rect(card.X + 6, card.Y + 7, cw * 0.3, 2.5), 1, 1);
            g.DrawRectangle(new SolidColorBrush(p.Text), null, new Rect(card.X + 6, card.Y + 14, cw * 0.62, 3), 1.5, 1.5);
        }

        // a primary and a secondary button
        g.DrawRectangle(new SolidColorBrush(p.Accent), null, new Rect(x, 72, w * 0.2, 10), 5, 5);
        g.DrawRectangle(new SolidColorBrush(p.Surface), new Pen(new SolidColorBrush(p.Border), 1), new Rect(x + w * 0.2 + 6, 72, w * 0.15, 10), 5, 5);
    }
}
