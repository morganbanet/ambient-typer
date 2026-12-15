using System.Drawing.Drawing2D;

namespace AmbientTyper;

/// <summary>
/// A drawing of a mouse whose buttons and wheel light up as you click and scroll (anywhere, while the window is
/// open). For Mechvibes packs, buttons with their own recorded sound get a dot.
/// </summary>
sealed class MouseView : DarkControl
{
    readonly Dictionary<string, float> glow = new();
    readonly HashSet<string> held = new();
    readonly System.Windows.Forms.Timer anim = new() { Interval = 16 };
    long lastTick;
    SoundPack? pack;
    int wheelDirection; // +1 up, -1 down: shown as an arrow while the wheel glows

    public MouseView()
    {
        BackColor = Theme.Surface;
        anim.Tick += (_, _) => Animate();
    }

    public SoundPack? Pack
    {
        get => pack;
        set { pack = value; Invalidate(); }
    }

    public void Activity(string code, bool down)
    {
        bool wheel = code.StartsWith("MouseWheel", StringComparison.Ordinal);
        string part = wheel ? "Wheel" : code;
        if (wheel) wheelDirection = code == "MouseWheelUp" ? 1 : -1;
        if (down && !wheel) held.Add(part); else held.Remove(part);
        if (down) glow[part] = 1f;
        if (!anim.Enabled) { lastTick = Environment.TickCount64; anim.Start(); }
        Invalidate();
    }

    void Animate()
    {
        long now = Environment.TickCount64;
        float dt = (now - lastTick) / 1000f;
        lastTick = now;
        foreach (var part in glow.Keys.ToList())
        {
            if (held.Contains(part)) continue;
            float v = glow[part] - dt / 0.35f;
            if (v <= 0) glow.Remove(part); else glow[part] = v;
        }
        if (glow.Count == 0) anim.Stop();
        Invalidate();
    }

    Color PartColor(string part, Color baseColor)
    {
        float lit = glow.GetValueOrDefault(part);
        return lit > 0 ? Theme.Mix(baseColor, Theme.Accent, lit) : baseColor;
    }

    bool HasOwnSound(string part) => pack is { PerKey.Count: > 0 } p &&
        (part == "Wheel" ? p.PerKey.ContainsKey("MouseWheelUp") || p.PerKey.ContainsKey("MouseWheelDown") : p.PerKey.ContainsKey(part));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(BackColor);

        float h = Height - S(8), w = h * 0.62f;
        var body = new RectangleF((Width - w) / 2, S(4), w, h);
        float split = body.Y + body.Height * 0.42f;

        using var bodyPath = Theme.RoundRect(body, w / 2);
        using (var brush = new SolidBrush(Theme.KeyCapDim)) g.FillPath(brush, bodyPath);

        // left and right buttons, clipped to the body outline
        var state = g.Save();
        g.SetClip(bodyPath);
        using (var left = new SolidBrush(PartColor("MouseLeft", Theme.KeyCap)))
            g.FillRectangle(left, body.X, body.Y, body.Width / 2, split - body.Y);
        using (var right = new SolidBrush(PartColor("MouseRight", Theme.KeyCap)))
            g.FillRectangle(right, body.X + body.Width / 2, body.Y, body.Width / 2, split - body.Y);
        g.Restore(state);

        using (var gap = new Pen(Theme.Surface, S(2.5f)))
        {
            g.DrawLine(gap, body.X + body.Width / 2, body.Y, body.X + body.Width / 2, split);
            g.DrawLine(gap, body.X, split, body.Right, split);
        }

        // scroll wheel (also the middle button)
        var wheel = new RectangleF(body.X + body.Width / 2 - S(7), body.Y + body.Height * 0.12f, S(14), body.Height * 0.2f);
        Color wheelColor = PartColor("Wheel", PartColor("MouseMiddle", Theme.Off));
        Theme.FillRound(g, wheelColor, wheel, S(7));
        using (var ridge = new Pen(Theme.Mix(wheelColor, Theme.Surface, 0.45f), S(1)))
            for (int i = 1; i < 5; i++)
            {
                float y = wheel.Y + wheel.Height * i / 5f;
                g.DrawLine(ridge, wheel.X + S(3), y, wheel.Right - S(3), y);
            }

        // scroll direction arrow while the wheel glows
        float wl = glow.GetValueOrDefault("Wheel");
        if (wl > 0)
        {
            float ax = body.Right + S(14), ay = wheel.Y + wheel.Height / 2, sz = S(7);
            var pts = wheelDirection > 0
                ? new[] { new PointF(ax, ay - sz), new PointF(ax - sz, ay + sz / 2), new PointF(ax + sz, ay + sz / 2) }
                : new[] { new PointF(ax, ay + sz), new PointF(ax - sz, ay - sz / 2), new PointF(ax + sz, ay - sz / 2) };
            using var arrow = new SolidBrush(Color.FromArgb((int)(255 * wl), Theme.Accent));
            g.FillPolygon(arrow, pts);
        }

        // side buttons (back / forward) on the left edge
        float sx = body.X - S(3), sw = S(6), sh = body.Height * 0.09f;
        Theme.FillRound(g, PartColor("Mouse5", Theme.Off), new RectangleF(sx, split + S(10), sw, sh), S(3));
        Theme.FillRound(g, PartColor("Mouse4", Theme.Off), new RectangleF(sx, split + S(14) + sh, sw, sh), S(3));

        // dots for buttons with their own recorded sound
        void Dot(string part, float x, float y)
        {
            if (!HasOwnSound(part)) return;
            float d = S(6);
            using var brush = new SolidBrush(glow.GetValueOrDefault(part) > 0.5f ? Theme.AccentText : Theme.Accent);
            g.FillEllipse(brush, x - d / 2, y - d / 2, d, d);
        }
        Dot("MouseLeft", body.X + body.Width * 0.22f, split - S(12));
        Dot("MouseRight", body.X + body.Width * 0.78f, split - S(12));
        Dot("Wheel", wheel.X + wheel.Width / 2, wheel.Bottom + S(9));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) anim.Dispose();
        base.Dispose(disposing);
    }
}
