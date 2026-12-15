namespace AmbientTyper;

/// <summary>
/// A small drawing of the main keyboard block. Keys light up as they're pressed (anywhere on the system,
/// while the window is open). For per-key packs, keys with their own recorded sound get a dot.
/// </summary>
sealed class KeyboardView : DarkControl
{
    record Key(string Code, string Label, float X, float Y, float W);

    const float UnitsWide = 15f, Rows = 5f;
    static readonly List<Key> Keys = BuildLayout();

    readonly Dictionary<string, float> glow = new();
    readonly HashSet<string> held = new();
    readonly System.Windows.Forms.Timer anim = new() { Interval = 16 };
    long lastTick;
    SoundPack? pack;

    public KeyboardView()
    {
        BackColor = Theme.Surface;
        anim.Tick += (_, _) => Animate();
    }

    public SoundPack? Pack
    {
        get => pack;
        set { pack = value; Invalidate(); }
    }

    public void Press(string code)
    {
        held.Add(code);
        glow[code] = 1f;
        StartAnim();
    }

    public void Release(string code)
    {
        held.Remove(code);
        StartAnim();
    }

    void StartAnim()
    {
        if (!anim.Enabled) { lastTick = Environment.TickCount64; anim.Start(); }
        Invalidate();
    }

    void Animate()
    {
        long now = Environment.TickCount64;
        float dt = (now - lastTick) / 1000f;
        lastTick = now;
        foreach (var code in glow.Keys.ToList())
        {
            if (held.Contains(code)) continue;
            float v = glow[code] - dt / 0.35f; // fade out over ~350 ms after release
            if (v <= 0) glow.Remove(code); else glow[code] = v;
        }
        if (glow.Count == 0) anim.Stop();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(BackColor);
        float unit = Math.Min(Width / UnitsWide, Height / Rows);
        float ox = (Width - unit * UnitsWide) / 2;
        float gap = Math.Max(2, unit * 0.1f);
        bool perKey = pack is { PerKey.Count: > 0 };

        foreach (var key in Keys)
        {
            var r = new RectangleF(ox + key.X * unit + gap / 2, key.Y * unit + gap / 2, key.W * unit - gap, unit - gap);
            bool hasOwnSound = perKey && pack!.PerKey.ContainsKey(key.Code);
            Color cap = perKey && !hasOwnSound ? Theme.KeyCapDim : Theme.KeyCap;
            float lit = glow.GetValueOrDefault(key.Code);
            if (lit > 0) cap = Theme.Mix(cap, Theme.Accent, lit);

            Theme.FillRound(g, cap, r, unit * 0.16f);
            Color text = lit > 0.5f ? Theme.AccentText : perKey && !hasOwnSound ? Theme.Faint : Theme.Muted;
            if (key.Label.Length > 0 && unit > 14)
                TextRenderer.DrawText(g, key.Label, Theme.KeyLabel, Rectangle.Round(r), text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            if (hasOwnSound)
            {
                float d = Math.Max(3, unit * 0.13f);
                using var dot = new SolidBrush(lit > 0.5f ? Theme.AccentText : Theme.Accent);
                g.FillEllipse(dot, r.Right - d - unit * 0.1f, r.Bottom - d - unit * 0.1f, d, d);
            }
        }
    }

    static List<Key> BuildLayout()
    {
        var keys = new List<Key>();
        void Row(int y, params (string code, string label, float w)[] row)
        {
            float x = 0;
            foreach (var (code, label, w) in row) { keys.Add(new Key(code, label, x, y, w)); x += w; }
        }
        static (string, string, float) K(string code, string label, float w = 1) => (code, label, w);
        static (string, string, float)[] Letters(string s) => s.Select(c => K("Key" + c, c.ToString())).ToArray();

        Row(0, new[] { K("Backquote", "`") }
            .Concat("1234567890".Select(c => K("Digit" + c, c.ToString())))
            .Concat(new[] { K("Minus", "-"), K("Equal", "="), K("Backspace", "⌫", 2) }).ToArray());
        Row(1, new[] { K("Tab", "Tab", 1.5f) }.Concat(Letters("QWERTYUIOP"))
            .Concat(new[] { K("BracketLeft", "["), K("BracketRight", "]"), K("Backslash", "\\", 1.5f) }).ToArray());
        Row(2, new[] { K("CapsLock", "Caps", 1.75f) }.Concat(Letters("ASDFGHJKL"))
            .Concat(new[] { K("Semicolon", ";"), K("Quote", "'"), K("Enter", "Enter", 2.25f) }).ToArray());
        Row(3, new[] { K("ShiftLeft", "Shift", 2.25f) }.Concat(Letters("ZXCVBNM"))
            .Concat(new[] { K("Comma", ","), K("Period", "."), K("Slash", "/"), K("ShiftRight", "Shift", 2.75f) }).ToArray());
        Row(4, K("ControlLeft", "Ctrl", 1.25f), K("MetaLeft", "Win", 1.25f), K("AltLeft", "Alt", 1.25f), K("Space", "", 6.25f),
            K("AltRight", "Alt", 1.25f), K("MetaRight", "Win", 1.25f), K("ContextMenu", "Menu", 1.25f), K("ControlRight", "Ctrl", 1.25f));
        return keys;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) anim.Dispose();
        base.Dispose(disposing);
    }
}
