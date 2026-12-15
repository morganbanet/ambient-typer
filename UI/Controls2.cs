using System.Drawing.Drawing2D;

namespace AmbientTyper;

/// <summary>A row of text tabs with an accent underline under the selected one.</summary>
sealed class TabBar : DarkControl
{
    readonly string[] tabs;
    int selected, hover = -1;

    public event Action<int>? SelectedChanged;

    public TabBar(params string[] tabs)
    {
        this.tabs = tabs;
        Font = Theme.TabFont;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value == selected || value < 0 || value >= tabs.Length) return;
            selected = value;
            Invalidate();
            SelectedChanged?.Invoke(value);
        }
    }

    List<RectangleF> TabRects(Graphics g)
    {
        var rects = new List<RectangleF>();
        float x = 0;
        foreach (string t in tabs)
        {
            float w = TextRenderer.MeasureText(g, t, Font, Size.Empty, TextFormatFlags.NoPadding).Width + S(28);
            rects.Add(new RectangleF(x, 0, w, Height));
            x += w + S(4);
        }
        return rects;
    }

    int HitTest(Point p)
    {
        using var g = CreateGraphics();
        var rects = TabRects(g);
        for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != hover) { hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h >= 0) { Focus(); SelectedIndex = h; }
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Right) SelectedIndex = Math.Min(tabs.Length - 1, selected + 1);
        if (e.KeyCode == Keys.Left) SelectedIndex = Math.Max(0, selected - 1);
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(BackColor);
        using (var line = new Pen(Theme.Border, 1)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        var rects = TabRects(g);
        for (int i = 0; i < tabs.Length; i++)
        {
            var r = rects[i];
            Color text = i == selected ? Theme.Text : i == hover ? Theme.Mix(Theme.Muted, Theme.Text, 0.5f) : Theme.Muted;
            TextRenderer.DrawText(g, tabs[i], Font, Rectangle.Round(r with { Height = r.Height - S(3) }), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (i == selected)
                Theme.FillRound(g, Theme.Accent, new RectangleF(r.X + S(10), Height - S(3), r.Width - S(20), S(3)), S(1.5f));
            if (i == selected && Focused)
                Theme.StrokeRound(g, Theme.Muted, new RectangleF(r.X + S(2), S(2), r.Width - S(4), Height - S(8)), S(6), 1);
        }
    }
}

/// <summary>Two or more mutually exclusive options in one pill.</summary>
sealed class Segmented : DarkControl
{
    readonly string[] options;
    int selected;

    public event Action<int>? SelectedChanged;

    public Segmented(params string[] options)
    {
        this.options = options;
        Font = Theme.Body;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value == selected || value < 0 || value >= options.Length) return;
            selected = value;
            Invalidate();
            SelectedChanged?.Invoke(value);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        SelectedIndex = Math.Clamp(e.X * options.Length / Math.Max(1, Width), 0, options.Length - 1);
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Right) SelectedIndex = Math.Min(options.Length - 1, selected + 1);
        if (e.KeyCode == Keys.Left) SelectedIndex = Math.Max(0, selected - 1);
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = S(8);
        Theme.FillRound(g, Theme.Surface, r, radius);
        Theme.StrokeRound(g, Focused ? Theme.Muted : Theme.Border, r, radius, 1);

        float w = r.Width / options.Length;
        for (int i = 0; i < options.Length; i++)
        {
            var seg = new RectangleF(r.X + i * w, r.Y, w, r.Height);
            if (i == selected) Theme.FillRound(g, Theme.Accent, RectangleF.Inflate(seg, -S(3), -S(3)), radius - S(2));
            TextRenderer.DrawText(g, options[i], i == selected ? Theme.BodyBold : Font, Rectangle.Round(seg),
                i == selected ? Theme.AccentText : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

/// <summary>A rounded dark text box with a magnifier and placeholder text.</summary>
sealed class SearchBox : Panel
{
    public TextBox Input { get; } = new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
        ForeColor = Theme.Text,
        Font = Theme.Body,
        PlaceholderText = "Search packs…",
    };

    public SearchBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Controls.Add(Input);
        Input.GotFocus += (_, _) => Invalidate();
        Input.LostFocus += (_, _) => Invalidate();
        Cursor = Cursors.IBeam;
        Click += (_, _) => Input.Focus();
    }

    float S(float v) => v * DeviceDpi / 96f;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int left = (int)S(34);
        Input.Bounds = new Rectangle(left, (Height - Input.PreferredHeight) / 2, Width - left - (int)S(10), Input.PreferredHeight);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.Surface, r, S(8));
        Theme.StrokeRound(g, Input.Focused ? Theme.Accent : Theme.Border, r, S(8), Input.Focused ? S(1.5f) : 1);

        // magnifier
        using var pen = new Pen(Theme.Muted, S(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = S(17), cy = Height / 2f - S(1), rad = S(5.5f);
        g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
        g.DrawLine(pen, cx + rad * 0.7f, cy + rad * 0.7f, cx + rad * 1.5f, cy + rad * 1.5f);
    }
}
