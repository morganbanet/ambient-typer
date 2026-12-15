using System.Drawing.Drawing2D;

namespace AmbientTyper;

/// <summary>Base for the custom-drawn controls: double-buffered, DPI-aware, tracks hover.</summary>
abstract class DarkControl : Control
{
    protected bool Hovered { get; private set; }

    protected DarkControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
    }

    /// <summary>Scales a 96-DPI measurement to the control's current DPI.</summary>
    protected float S(float v) => v * DeviceDpi / 96f;

    protected static Graphics Prepare(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return e.Graphics;
    }

    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
}

/// <summary>A rounded "card" panel that hosts other controls.</summary>
sealed class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float r = 12 * DeviceDpi / 96f;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, Height - 1), r);
        Theme.StrokeRound(g, Theme.Border, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), r, 1);
    }
}

/// <summary>An on/off pill switch with a short slide animation.</summary>
sealed class ToggleSwitch : DarkControl
{
    readonly System.Windows.Forms.Timer anim = new() { Interval = 15 };
    bool isOn;
    float knob; // 0 = off position, 1 = on position

    /// <summary>Raised only when the user flips the switch.</summary>
    public event Action<bool>? Toggled;

    public ToggleSwitch()
    {
        Size = new Size(44, 24);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        anim.Tick += (_, _) =>
        {
            float target = isOn ? 1 : 0;
            knob += Math.Sign(target - knob) * 0.2f;
            if (Math.Abs(target - knob) < 0.2f) { knob = target; anim.Stop(); }
            Invalidate();
        };
    }

    public bool Checked
    {
        get => isOn;
        set
        {
            if (isOn == value) return;
            isOn = value;
            if (IsHandleCreated && Visible) anim.Start(); else knob = value ? 1 : 0;
            Invalidate();
        }
    }

    void Flip()
    {
        Checked = !Checked;
        Toggled?.Invoke(Checked);
    }

    protected override void OnClick(EventArgs e) { Focus(); Flip(); base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { Flip(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        var track = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        Color off = Hovered ? Theme.Shade(Theme.Off, 0.08f) : Theme.Off;
        Theme.FillRound(g, Theme.Mix(off, Theme.Accent, knob), track, track.Height / 2);
        if (Focused) Theme.StrokeRound(g, Theme.Mix(Theme.Accent, Color.White, 0.4f), track, track.Height / 2, S(1.5f));

        float d = track.Height - S(6);
        float x = track.X + S(3) + (track.Width - d - S(6)) * knob;
        using var brush = new SolidBrush(Color.White);
        g.FillEllipse(brush, x, track.Y + S(3), d, d);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) anim.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A horizontal 0..1 slider. ValueChanged fires while dragging, ValueCommitted on release.</summary>
sealed class VolumeSlider : DarkControl
{
    float value = 0.5f;
    bool dragging;

    public event Action<float>? ValueChanged;
    public event Action<float>? ValueCommitted;
    public bool IsDragging => dragging;

    public VolumeSlider()
    {
        Size = new Size(200, 24);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    public float Value
    {
        get => value;
        set { this.value = Math.Clamp(value, 0f, 1f); Invalidate(); }
    }

    float Pad => S(9);

    float ValueAt(int x) => Math.Clamp((x - Pad) / (Width - 2 * Pad), 0f, 1f);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Focus();
        dragging = true;
        Value = ValueAt(e.X);
        ValueChanged?.Invoke(value);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        Value = ValueAt(e.X);
        ValueChanged?.Invoke(value);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        ValueCommitted?.Invoke(value);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Nudge(e.Delta > 0 ? 0.05f : -0.05f);
        if (e is HandledMouseEventArgs h) h.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Right or Keys.Up) Nudge(0.05f);
        else if (e.KeyCode is Keys.Left or Keys.Down) Nudge(-0.05f);
        base.OnKeyDown(e);
    }

    void Nudge(float delta)
    {
        Value = MathF.Round((value + delta) * 20) / 20;
        ValueChanged?.Invoke(value);
        ValueCommitted?.Invoke(value);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        float cy = Height / 2f, h = S(5);
        var track = new RectangleF(Pad, cy - h / 2, Width - 2 * Pad, h);
        Theme.FillRound(g, Theme.Off, track, h / 2);
        var fill = track with { Width = track.Width * value };
        if (fill.Width > 0.5f) Theme.FillRound(g, Theme.Accent, fill, h / 2);

        float r = dragging || Hovered ? S(9) : S(8);
        float x = track.X + track.Width * value;
        using (var ring = new SolidBrush(Theme.Mix(Theme.Accent, Color.White, Focused ? 0.55f : 0.2f)))
            g.FillEllipse(ring, x - r, cy - r, r * 2, r * 2);
        using (var dot = new SolidBrush(Color.White))
            g.FillEllipse(dot, x - r + S(3), cy - r + S(3), r * 2 - S(6), r * 2 - S(6));
    }
}

/// <summary>A rounded button: filled accent when Primary, outlined otherwise.</summary>
sealed class FlatButton : DarkControl
{
    bool pressed;

    public bool Primary { get; set; }

    public FlatButton()
    {
        Size = new Size(120, 34);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        Font = Theme.BodyBold;
    }

    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Focus(); Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = S(8);

        Color fill, text;
        if (Primary)
        {
            fill = pressed ? Theme.Mix(Theme.Accent, Color.Black, 0.15f) : Hovered ? Theme.Mix(Theme.Accent, Color.White, 0.12f) : Theme.Accent;
            text = Theme.AccentText;
        }
        else
        {
            fill = pressed ? Theme.Mix(Theme.SurfaceHover, Color.Black, 0.2f) : Hovered ? Theme.SurfaceHover : Theme.Surface;
            text = Enabled ? Theme.Text : Theme.Faint;
        }
        Theme.FillRound(g, fill, r, radius);
        if (!Primary) Theme.StrokeRound(g, Theme.Border, r, radius, 1);
        if (Focused) Theme.StrokeRound(g, Theme.Mix(Theme.Accent, Color.White, 0.3f), r, radius, S(1.5f));

        TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>A clickable card for one sound pack, with a little waveform of one of its sounds.</summary>
sealed class PackCard : DarkControl
{
    readonly float[] bars;
    bool selected;

    public SoundPack Pack { get; }
    public event Action<SoundPack>? Chosen;

    public PackCard(SoundPack pack)
    {
        Pack = pack;
        Cursor = Cursors.Hand;
        BackColor = Theme.Bg;
        bars = Waveform(pack, 20);
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = pack.Name;
        AccessibleRole = AccessibleRole.RadioButton;
    }

    public bool Selected
    {
        get => selected;
        set { if (selected != value) { selected = value; Invalidate(); } }
    }

    protected override void OnClick(EventArgs e) { Focus(); Chosen?.Invoke(Pack); base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { Chosen?.Invoke(Pack); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    static float[] Waveform(SoundPack pack, int count)
    {
        var clip = pack.Keys.FirstOrDefault() ?? pack.PerKey.Values.FirstOrDefault()?.Down ?? pack.Space.FirstOrDefault();
        var result = new float[count];
        if (clip == null || clip.Length == 0) return result;
        // Show at most the first 150 ms so short clicks fill the card.
        int len = Math.Min(clip.Length, AudioEngine.SampleRate * 15 / 100);
        float max = 1e-6f;
        for (int b = 0; b < count; b++)
        {
            int start = b * len / count, end = Math.Max(start + 1, (b + 1) * len / count);
            float peak = 0;
            for (int i = start; i < end && i < clip.Length; i++) peak = Math.Max(peak, Math.Abs(clip[i]));
            result[b] = peak;
            max = Math.Max(max, peak);
        }
        for (int b = 0; b < count; b++) result[b] = MathF.Sqrt(result[b] / max); // sqrt so quiet tails stay visible
        return result;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2) - 1, Height - S(2) - 1);
        float radius = S(10);

        Theme.FillRound(g, Hovered || selected ? Theme.SurfaceHover : Theme.Surface, r, radius);
        if (selected) Theme.StrokeRound(g, Theme.Accent, r, radius, S(2));
        else Theme.StrokeRound(g, Focused ? Theme.Muted : Theme.Border, r, radius, 1);

        // waveform on the right
        float waveW = S(54), waveH = Height - S(36);
        float wx = r.Right - waveW - S(14), wy = r.Y + (r.Height - waveH) / 2;
        float barW = waveW / bars.Length;
        using (var brush = new SolidBrush(selected ? Theme.Accent : Theme.Faint))
            for (int i = 0; i < bars.Length; i++)
            {
                float h = Math.Max(S(2), bars[i] * waveH);
                g.FillRectangle(brush, wx + i * barW, wy + (waveH - h) / 2, Math.Max(1, barW - S(1)), h);
            }

        // text on the left
        int left = (int)(r.X + S(16));
        int textW = (int)(wx - left - S(10));
        var badge = Pack.Source switch { PackSource.Mechvibes => "MECHVIBES", PackSource.Folder => "CUSTOM", _ => "BUILT-IN" };
        TextRenderer.DrawText(g, badge, Theme.Section, new Rectangle(left, (int)(r.Y + S(13)), textW, (int)S(14)),
            selected ? Theme.Accent : Theme.Faint, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Pack.Name, Theme.CardTitle, new Rectangle(left, (int)(r.Y + S(29)), textW, (int)S(22)),
            Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        string sub = Pack.Source == PackSource.BuiltIn ? BuiltInBlurb(Pack.Name) : Pack.Description.Replace("Mechvibes pack · ", "");
        TextRenderer.DrawText(g, sub, Theme.Small, new Rectangle(left, (int)(r.Y + S(52)), textW, (int)S(18)),
            Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    static string BuiltInBlurb(string name) => name switch
    {
        BuiltInPacks.DefaultPackName => "Crisp, tactile blue switches",
        "Mechanical — thocky" => "Deep, lubed linear switches",
        "Typewriter" => "Clacks, with a bell on Enter",
        "Soft laptop keys" => "Quiet low-profile keys",
        "Bubble pop" => "Playful little pops",
        BuiltInPacks.DefaultMousePackName => "Crisp microswitch clicks",
        "Soft click" => "Quiet, muted switches",
        _ => "Built in",
    };
}

/// <summary>A scrolling grid of pack cards, three per row.</summary>
sealed class PackGallery : Panel
{
    const int Columns = 3;
    readonly List<PackCard> cards = new();

    public event Action<SoundPack>? PackChosen;

    public PackGallery()
    {
        AutoScroll = true;
        BackColor = Theme.Bg;
        DoubleBuffered = true;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.UseThemedScrollbars(Handle);
    }

    public void SetPacks(IReadOnlyList<SoundPack> packs, SoundPack selected)
    {
        bool same = packs.Count == cards.Count && packs.Select((p, i) => cards[i].Pack == p).All(x => x);
        if (!same)
        {
            SuspendLayout();
            foreach (var c in cards) { Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            foreach (var p in packs)
            {
                var card = new PackCard(p);
                card.Chosen += pack => PackChosen?.Invoke(pack);
                cards.Add(card);
                Controls.Add(card);
            }
            ResumeLayout();
            ArrangeCards();
        }
        foreach (var c in cards) c.Selected = c.Pack == selected;
    }

    public void ScrollToSelected()
    {
        var sel = cards.FirstOrDefault(c => c.Selected);
        if (sel != null) ScrollControlIntoView(sel);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        ArrangeCards();
    }

    void ArrangeCards()
    {
        if (cards.Count == 0) return;
        float scale = DeviceDpi / 96f;
        int gap = (int)(10 * scale);
        int cardH = (int)(80 * scale);
        int rows = (cards.Count + Columns - 1) / Columns;
        // Leave room for the scrollbar if the cards won't fit, so the layout doesn't jump.
        bool needsScroll = rows * (cardH + gap) - gap > Height;
        int width = Width - (needsScroll ? SystemInformation.VerticalScrollBarWidth + gap / 2 : 0);
        int cardW = (width - gap * (Columns - 1)) / Columns;
        var scroll = AutoScrollPosition;
        for (int i = 0; i < cards.Count; i++)
        {
            int col = i % Columns, row = i / Columns;
            cards[i].Bounds = new Rectangle(col * (cardW + gap) + scroll.X, row * (cardH + gap) + scroll.Y, cardW, cardH);
        }
    }
}

static class Native
{
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Scrollbars that match a dark or light theme.</summary>
    public static void UseThemedScrollbars(IntPtr hwnd)
    {
        try { SetWindowTheme(hwnd, Theme.IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
    }

    /// <summary>Title bar in the theme's colours (dark mode on Windows 10 20H1+, tinted on Windows 11).</summary>
    public static void UseThemedTitleBar(IntPtr hwnd)
    {
        try
        {
            int dark = Theme.IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            int caption = ColorRef(Theme.Bg), text = ColorRef(Theme.Text);
            DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
            DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));    // DWMWA_TEXT_COLOR
        }
        catch { }
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
