namespace AmbientTyper;

/// <summary>A clickable theme swatch: a tiny mock-up of the window drawn in that theme's colours.</summary>
sealed class ThemeCard : DarkControl
{
    public ThemePalette Palette { get; }
    public event Action<ThemePalette>? Chosen;

    public ThemeCard(ThemePalette palette)
    {
        Palette = palette;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = palette.Name + " theme";
        AccessibleRole = AccessibleRole.RadioButton;
    }

    bool Selected => Theme.Current == Palette;

    protected override void OnClick(EventArgs e) { Chosen?.Invoke(Palette); base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { Chosen?.Invoke(Palette); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2) - 1, Height - S(2) - 1);
        float radius = S(12);
        Theme.FillRound(g, Hovered || Selected ? Theme.SurfaceHover : Theme.Surface, r, radius);
        if (Selected) Theme.StrokeRound(g, Theme.Accent, r, radius, S(2));
        else Theme.StrokeRound(g, Focused ? Theme.Muted : Theme.Border, r, radius, 1);

        // --- mini window in the card's own palette ---
        var p = Palette;
        var win = new RectangleF(r.X + S(12), r.Y + S(12), r.Width - S(24), r.Height - S(66));
        Theme.FillRound(g, p.Bg, win, S(8));
        Theme.StrokeRound(g, p.Border, win, S(8), 1);
        float x = win.X + S(12), y = win.Y + S(11);
        // title and subtitle lines
        Theme.FillRound(g, p.Text, new RectangleF(x, y, win.Width * 0.38f, S(7)), S(3.5f));
        Theme.FillRound(g, p.Muted, new RectangleF(x, y + S(12), win.Width * 0.55f, S(4)), S(2));
        // power switch, top right
        var sw = new RectangleF(win.Right - S(34), y - S(1), S(22), S(12));
        Theme.FillRound(g, p.Accent, sw, S(6));
        using (var knob = new SolidBrush(Color.White)) g.FillEllipse(knob, sw.Right - S(11), sw.Y + S(1.5f), S(9), S(9));
        // three little pack cards, the middle one selected
        float cy = y + S(26), cw = (win.Width - S(24) - S(12)) / 3, ch = win.Bottom - cy - S(26);
        for (int i = 0; i < 3; i++)
        {
            var card = new RectangleF(x + i * (cw + S(6)), cy, cw, ch);
            Theme.FillRound(g, p.Surface, card, S(5));
            Theme.StrokeRound(g, i == 1 ? p.Accent : p.Border, card, S(5), i == 1 ? S(1.5f) : 1);
            Theme.FillRound(g, i == 1 ? p.Accent : p.Faint, new RectangleF(card.X + S(6), card.Y + S(6), cw * 0.35f, S(3)), S(1.5f));
            Theme.FillRound(g, p.Text, new RectangleF(card.X + S(6), card.Y + S(13), cw * 0.6f, S(4)), S(2));
        }
        // a primary button and an outlined one
        float by = win.Bottom - S(19);
        Theme.FillRound(g, p.Accent, new RectangleF(x, by, S(46), S(11)), S(4));
        Theme.FillRound(g, p.Surface, new RectangleF(x + S(52), by, S(34), S(11)), S(4));
        Theme.StrokeRound(g, p.Border, new RectangleF(x + S(52), by, S(34), S(11)), S(4), 1);

        // --- name and blurb ---
        int left = (int)(r.X + S(14));
        int textW = (int)(r.Width - S(28));
        TextRenderer.DrawText(g, p.Name, Theme.CardTitle, new Rectangle(left, (int)(win.Bottom + S(10)), textW, (int)S(22)),
            Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Selected)
            TextRenderer.DrawText(g, "IN USE", Theme.Section, new Rectangle(left, (int)(win.Bottom + S(12)), textW, (int)S(16)),
                Theme.Accent, TextFormatFlags.NoPadding | TextFormatFlags.Right);
        TextRenderer.DrawText(g, p.Blurb, Theme.Small, new Rectangle(left, (int)(win.Bottom + S(32)), textW, (int)S(18)),
            Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>One excluded app: icon, name, exe name and a Remove button.</summary>
sealed class ExcludedAppRow : DarkControl
{
    readonly FlatButton remove = new() { Text = "Remove", Size = new Size(84, 30) };
    readonly Bitmap? icon;

    public ExcludedApp App { get; }
    public event Action<ExcludedApp>? RemoveClicked;

    public ExcludedAppRow(ExcludedApp app)
    {
        App = app;
        BackColor = Theme.Surface;
        remove.BackColor = Theme.Surface;
        remove.AccessibleName = "Remove " + app.Name;
        remove.Click += (_, _) => RemoveClicked?.Invoke(App);
        Controls.Add(remove);
        try
        {
            if (app.Path != null && File.Exists(app.Path))
                icon = Icon.ExtractAssociatedIcon(app.Path)?.ToBitmap();
        }
        catch { }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        remove.Location = new Point(Width - remove.Width - (int)S(4), (Height - remove.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(BackColor);
        float isz = S(24);
        var iconRect = new RectangleF(S(4), (Height - isz) / 2, isz, isz);
        if (icon != null)
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, iconRect);
        }
        else
        {
            Theme.FillRound(g, Theme.KeyCap, iconRect, S(6));
            TextRenderer.DrawText(g, App.Name.Length > 0 ? App.Name[..1].ToUpperInvariant() : "?", Theme.BodyBold,
                Rectangle.Round(iconRect), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        int left = (int)(iconRect.Right + S(12)), textW = Width - left - remove.Width - (int)S(16);
        var nameSize = TextRenderer.MeasureText(g, App.Name, Theme.BodyBold, new Size(textW, Height), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        int nameW = Math.Min(textW, nameSize.Width);
        TextRenderer.DrawText(g, App.Name, Theme.BodyBold, new Rectangle(left, 0, nameW, Height), Theme.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, App.Exe, Theme.Small, new Rectangle(left + nameW + (int)S(10), 0, Math.Max(0, textW - nameW - (int)S(10)), Height),
            Theme.Faint, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) icon?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>The Settings tab: theme picker and the list of apps that stay silent.</summary>
sealed class SettingsPage : Panel
{
    readonly TrayApp app;
    readonly List<ThemeCard> themeCards = new();
    readonly CardPanel excludedCard;
    readonly Panel appList = new() { AutoScroll = true };
    readonly Label emptyLabel;
    readonly ToggleSwitch mouseTooSwitch = new();
    readonly FlatButton addButton = new() { Text = "Add app…", Primary = true, Size = new Size(118, 34) };
    readonly ContextMenuStrip addMenu = new();
    readonly List<ExcludedAppRow> rows = new();

    public SettingsPage(TrayApp app)
    {
        this.app = app;
        BackColor = Theme.Bg;
        DoubleBuffered = true;
        Size = new Size(804, 516); // the designed size, so anchored children keep their margins when it's resized

        Controls.Add(MakeLabel("APPEARANCE", Theme.Section, Theme.Muted, new Point(2, 2), Theme.Bg));
        foreach (var palette in Theme.All)
        {
            var card = new ThemeCard(palette) { BackColor = Theme.Bg };
            card.Chosen += p => app.SetTheme(p.Name);
            themeCards.Add(card);
            Controls.Add(card);
        }

        Controls.Add(MakeLabel("QUIET APPS", Theme.Section, Theme.Muted, new Point(2, 200), Theme.Bg));
        excludedCard = new CardPanel { Bounds = new Rectangle(0, 222, 804, 294), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        excludedCard.Controls.Add(MakeLabel("No sounds while typing in these apps", Theme.BodyBold, Theme.Text, new Point(18, 16), Theme.Surface));
        excludedCard.Controls.Add(MakeLabel("Handy for games, music software and video calls.", Theme.Small, Theme.Muted, new Point(18, 38), Theme.Surface));

        var mouseLabel = MakeLabel("Mute mouse clicks over them too", Theme.Body, Theme.Text, new Point(486, 22), Theme.Surface);
        mouseLabel.AutoSize = false;
        mouseLabel.Bounds = new Rectangle(440, 18, 286, 24);
        mouseLabel.TextAlign = ContentAlignment.MiddleRight;
        mouseLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        excludedCard.Controls.Add(mouseLabel);
        mouseTooSwitch.Location = new Point(738, 18);
        mouseTooSwitch.BackColor = Theme.Surface;
        mouseTooSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        mouseTooSwitch.AccessibleName = "Mute mouse clicks over quiet apps too";
        mouseTooSwitch.Toggled += app.SetExcludeMouseToo;
        excludedCard.Controls.Add(mouseTooSwitch);

        appList.BackColor = Theme.Surface;
        appList.Bounds = new Rectangle(14, 66, 776, 170);
        appList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        appList.HandleCreated += (_, _) => Native.UseThemedScrollbars(appList.Handle);
        appList.Resize += (_, _) => ArrangeRows();
        excludedCard.Controls.Add(appList);

        emptyLabel = MakeLabel("No apps yet. Click \"Add app…\" and pick one that's open, or browse for its program file.",
            Theme.Body, Theme.Faint, Point.Empty, Theme.Surface);
        emptyLabel.AutoSize = false;
        emptyLabel.Dock = DockStyle.Fill;
        emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
        appList.Controls.Add(emptyLabel);

        addButton.Location = new Point(18, 246);
        addButton.BackColor = Theme.Surface;
        addButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        addButton.Click += (_, _) => ShowAddMenu();
        excludedCard.Controls.Add(addButton);
        var hint = MakeLabel("Sounds stop while that app is in front, then come back when you switch away.",
            Theme.Small, Theme.Faint, new Point(148, 255), Theme.Surface);
        hint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        excludedCard.Controls.Add(hint);
        Controls.Add(excludedCard);

        addMenu.ShowImageMargin = true;
        app.StateChanged += RefreshState;
        RefreshState();
    }

    static Label MakeLabel(string text, Font font, Color color, Point location, Color back) => new()
    {
        Text = text, Font = font, ForeColor = color, BackColor = back, Location = location, AutoSize = true, UseMnemonic = false,
    };

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        // Theme cards share the width; the excluded-apps card is anchored.
        float scale = DeviceDpi / 96f;
        int gap = (int)(10 * scale), top = (int)(24 * scale), h = (int)(160 * scale);
        int w = (ClientSize.Width - gap * (themeCards.Count - 1)) / Math.Max(1, themeCards.Count);
        for (int i = 0; i < themeCards.Count; i++) themeCards[i].Bounds = new Rectangle(i * (w + gap), top, w, h);
    }

    void RefreshState()
    {
        if (IsDisposed) return;
        var s = app.Settings;
        mouseTooSwitch.Checked = s.ExcludeMouseToo;
        foreach (var c in themeCards) c.Invalidate();

        var wanted = s.ExcludedApps;
        bool same = wanted.Count == rows.Count && wanted.Select((a, i) => rows[i].App == a).All(x => x);
        if (same) return;
        appList.SuspendLayout();
        foreach (var r in rows) { appList.Controls.Remove(r); r.Dispose(); }
        rows.Clear();
        foreach (var a in wanted)
        {
            var row = new ExcludedAppRow(a);
            row.RemoveClicked += x => app.RemoveExcludedApp(x.Exe);
            rows.Add(row);
            appList.Controls.Add(row);
        }
        emptyLabel.Visible = rows.Count == 0;
        appList.ResumeLayout();
        ArrangeRows();
    }

    void ArrangeRows()
    {
        float scale = DeviceDpi / 96f;
        int rowH = (int)(40 * scale), y = 0;
        bool scroll = rows.Count * rowH > appList.ClientSize.Height;
        int width = appList.ClientSize.Width - (scroll && !appList.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
        int top = appList.AutoScrollPosition.Y;
        foreach (var row in rows)
        {
            row.Bounds = new Rectangle(0, y + top, width, rowH);
            y += rowH;
        }
    }

    void ShowAddMenu()
    {
        foreach (ToolStripItem item in addMenu.Items) item.Image?.Dispose();
        addMenu.Items.Clear();
        var excluded = app.Settings.ExcludedApps;
        var running = AppFilter.RunningApps()
            .Where(r => !excluded.Any(e => e.Exe.Equals(Path.GetFileName(r.Path), StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        if (running.Count > 0)
        {
            addMenu.Items.Add(new ToolStripLabel("Open apps") { ForeColor = SystemColors.GrayText });
            foreach (var (path, name) in running)
            {
                Image? img = null;
                try { img = Icon.ExtractAssociatedIcon(path)?.ToBitmap(); } catch { }
                string exePath = path;
                addMenu.Items.Add(new ToolStripMenuItem(name, img, (_, _) => app.AddExcludedApp(exePath)) { ToolTipText = Path.GetFileName(path) });
            }
            addMenu.Items.Add(new ToolStripSeparator());
        }
        addMenu.Items.Add(new ToolStripMenuItem("Browse for a program…", null, (_, _) => BrowseForApp()));
        addMenu.Show(addButton, new Point(0, addButton.Height + 2));
    }

    void BrowseForApp()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose an app to keep quiet",
            Filter = "Programs (*.exe)|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) app.AddExcludedApp(dialog.FileName);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            app.StateChanged -= RefreshState;
            foreach (ToolStripItem item in addMenu.Items) item.Image?.Dispose();
            addMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
