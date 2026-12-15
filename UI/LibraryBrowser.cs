namespace AmbientTyper;

/// <summary>One pack in the library list: icon, name, author/license/size, and an Install/Use/Update button.</summary>
sealed class LibraryRow : DarkControl
{
    readonly FlatButton action = new() { Size = new Size(112, 34) };
    Rectangle nameRect;
    bool overName;

    public LibraryPack Pack { get; }
    public Image? Icon { get; set; }
    public event Action<LibraryRow>? ActionClicked;
    public event Action<LibraryRow>? NameClicked;

    public LibraryRow(LibraryPack pack)
    {
        Pack = pack;
        BackColor = Theme.Bg;
        Height = 76;
        Controls.Add(action);
        action.BackColor = Theme.Surface;
        action.Click += (_, _) => ActionClicked?.Invoke(this);
        AccessibleName = pack.Name;
    }

    /// <summary>Sets the button text and style. Disabled buttons look muted and ignore clicks.</summary>
    public void SetAction(string text, bool primary, bool enabled)
    {
        action.Text = text;
        action.Primary = primary && enabled;
        action.Enabled = enabled;
        action.Cursor = enabled ? Cursors.Hand : Cursors.Default;
        action.Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        action.Location = new Point(Width - action.Width - (int)S(14), (Height - action.Height) / 2);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool over = nameRect.Contains(e.Location);
        if (over != overName) { overName = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { overName = false; Cursor = Cursors.Default; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (nameRect.Contains(e.Location)) NameClicked?.Invoke(this);
        base.OnMouseClick(e);
    }

    static string FormatSize(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1048576.0:0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.Surface, r, S(10));
        Theme.StrokeRound(g, Theme.Border, r, S(10), 1);

        // icon or a lettered placeholder
        float isz = S(48);
        var iconRect = new RectangleF(S(14), (Height - isz) / 2, isz, isz);
        using (var clip = Theme.RoundRect(iconRect, S(8)))
        {
            if (Icon != null)
            {
                var state = g.Save();
                g.SetClip(clip);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(Icon, iconRect);
                g.Restore(state);
            }
            else
            {
                using var brush = new SolidBrush(Theme.Mix(Theme.Surface, Theme.Accent, Pack.Kind == PackKind.Mouse ? 0.18f : 0.28f));
                g.FillPath(brush, clip);
                string letter = Pack.Name.Trim() is { Length: > 0 } n ? n[..1].ToUpperInvariant() : "?";
                TextRenderer.DrawText(g, letter, Theme.CardTitle, Rectangle.Round(iconRect), Theme.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        int left = (int)(iconRect.Right + S(14));
        int textW = Width - left - action.Width - (int)S(30);

        // name (clickable: opens the pack's page on mechvibes.com)
        var nameFont = overName ? Theme.CardTitleUnderline : Theme.CardTitle;
        var nameSize = TextRenderer.MeasureText(g, Pack.Name, nameFont, new Size(textW, (int)S(22)), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        nameRect = new Rectangle(left, (int)S(11), Math.Min(textW, nameSize.Width), (int)S(22));
        TextRenderer.DrawText(g, Pack.Name, nameFont, new Rectangle(left, (int)S(11), textW, (int)S(22)), Theme.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        var meta = new List<string>();
        if (Pack.BuiltIn) meta.Add("Official");
        if (!string.IsNullOrWhiteSpace(Pack.Author)) meta.Add("by " + Pack.Author);
        if (!string.IsNullOrWhiteSpace(Pack.License)) meta.Add(Pack.License!);
        meta.Add(FormatSize(Pack.ZipSize));
        meta.Add($"{Pack.Downloads:N0} download{(Pack.Downloads == 1 ? "" : "s")}");
        TextRenderer.DrawText(g, string.Join("  ·  ", meta), Theme.Small, new Rectangle(left, (int)S(34), textW, (int)S(17)), Theme.Muted,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        string desc = (Pack.Description ?? "").ReplaceLineEndings(" ").Trim();
        if (desc.Length == 0 && Pack.SoundProfiles is { Length: > 0 } profiles) desc = string.Join(", ", profiles);
        TextRenderer.DrawText(g, desc, Theme.Small, new Rectangle(left, (int)S(52), textW, (int)S(17)), Theme.Faint,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Icon?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>The "Get more packs" tab: search and install packs from the Mechvibes community library.</summary>
sealed class LibraryBrowser : Panel
{
    readonly TrayApp app;
    readonly SearchBox search = new();
    readonly Segmented kindPicker = new("Keyboard", "Mouse");
    readonly Segmented sortPicker = new("Newest", "Popular");
    readonly ToggleSwitch officialSwitch = new() { Checked = true }; // official Mechvibes packs first; switch off for all
    readonly Panel list = new() { AutoScroll = true, BackColor = Theme.Bg };
    readonly FlatButton more = new() { Text = "Load more", Size = new Size(160, 34) };
    readonly Label status;
    readonly System.Windows.Forms.Timer debounce = new() { Interval = 450 };
    readonly List<LibraryRow> rows = new();
    CancellationTokenSource? loadCts;
    string? nextCursor;
    bool loaded;
    LibraryRow? installing;
    CancellationTokenSource? installCts;

    public LibraryBrowser(TrayApp app)
    {
        this.app = app;
        BackColor = Theme.Bg;
        DoubleBuffered = true;
        Size = new Size(804, 516); // the designed size, so anchored children keep their margins when it's resized

        search.Bounds = new Rectangle(0, 0, 280, 36);
        search.Input.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        search.Input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; debounce.Stop(); Reload(); }
        };
        debounce.Tick += (_, _) => { debounce.Stop(); Reload(); };

        kindPicker.Bounds = new Rectangle(292, 0, 180, 36);
        kindPicker.AccessibleName = "Pack type";
        kindPicker.SelectedChanged += _ => Reload();
        sortPicker.Bounds = new Rectangle(482, 0, 160, 36);
        sortPicker.AccessibleName = "Sort order";
        sortPicker.SelectedChanged += _ => Reload();

        var officialLabel = new Label
        {
            Text = "Official only", Font = Theme.Body, ForeColor = Theme.Muted, BackColor = Theme.Bg,
            Bounds = new Rectangle(646, 0, 108, 36), TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true,
        };
        officialSwitch.Location = new Point(760, 6);
        officialSwitch.AccessibleName = "Official packs only";
        officialSwitch.Toggled += _ => Reload();

        list.Bounds = new Rectangle(0, 48, 804, 434);
        list.HandleCreated += (_, _) => Native.UseThemedScrollbars(list.Handle);
        list.Resize += (_, _) => ArrangeRows();
        more.Click += (_, _) => { if (nextCursor != null) _ = LoadAsync(append: true); else Reload(); };
        list.Controls.Add(more);

        status = new Label
        {
            Font = Theme.Small, ForeColor = Theme.Muted, BackColor = Theme.Bg, AutoEllipsis = true,
            Bounds = new Rectangle(0, 490, 460, 22), TextAlign = ContentAlignment.MiddleLeft,
        };
        var credit = new LinkLabel
        {
            Text = "Packs by the Mechvibes community · mechvibes.com", Font = Theme.Small, BackColor = Theme.Bg,
            LinkColor = Theme.Muted, ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Muted,
            Bounds = new Rectangle(464, 490, 340, 22), TextAlign = ContentAlignment.MiddleRight,
            LinkBehavior = LinkBehavior.HoverUnderline,
        };
        credit.LinkClicked += (_, _) => app.OpenUrl(LibraryClient.Base + "/sound-packs");

        officialLabel.Anchor = officialSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        credit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        Controls.AddRange(new Control[] { search, kindPicker, sortPicker, officialLabel, officialSwitch, list, status, credit });
        app.StateChanged += RefreshRowStates;
    }

    /// <summary>Called when the tab is shown. Loads the first page the first time.</summary>
    public void Activate(PackKind? kind = null)
    {
        if (kind is { } k && kindPicker.SelectedIndex != (int)k)
        {
            kindPicker.SelectedIndex = (int)k; // triggers a reload
            return;
        }
        if (!loaded) Reload();
    }

    void Reload()
    {
        loaded = true;
        _ = LoadAsync(append: false);
    }

    async Task LoadAsync(bool append)
    {
        loadCts?.Cancel();
        var cts = loadCts = new CancellationTokenSource();

        if (!append)
        {
            list.SuspendLayout();
            // A row that is mid-install is detached but kept alive; it's disposed when the install finishes.
            foreach (var row in rows) { list.Controls.Remove(row); if (row != installing) row.Dispose(); }
            rows.Clear();
            nextCursor = null;
            list.AutoScrollPosition = Point.Empty;
            list.ResumeLayout();
        }
        more.Visible = false;
        SetStatus("Loading packs from mechvibes.com…", Theme.Muted);
        ArrangeRows();

        try
        {
            var kind = kindPicker.SelectedIndex == 1 ? PackKind.Mouse : PackKind.Keyboard;
            var page = await LibraryClient.ListAsync(search.Input.Text, kind, sortPicker.SelectedIndex == 1,
                officialSwitch.Checked, append ? nextCursor : null, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            list.SuspendLayout();
            foreach (var pack in page.Packs.Where(p => p.Kind == kind))
            {
                var row = new LibraryRow(pack);
                row.ActionClicked += OnRowAction;
                row.NameClicked += r => app.OpenUrl(r.Pack.PageUrl);
                rows.Add(row);
                list.Controls.Add(row);
                _ = LoadIconAsync(row, cts.Token);
            }
            list.ResumeLayout();
            nextCursor = page.NextCursor;
            RefreshRowStates();

            more.Text = "Load more";
            more.Visible = nextCursor != null;
            SetStatus(rows.Count == 0 ? "No packs match your search." : $"Showing {rows.Count} pack{(rows.Count == 1 ? "" : "s")}.", Theme.Muted);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (!IsDisposed)
        {
            more.Text = "Try again";
            more.Visible = true;
            SetStatus("Couldn't reach mechvibes.com. Check your connection and try again. (" + ex.Message + ")", Theme.Warning);
        }
        finally
        {
            ArrangeRows();
        }
    }

    static async Task LoadIconAsync(LibraryRow row, CancellationToken ct)
    {
        var icon = await LibraryClient.LoadIconAsync(row.Pack.IconUrl, ct);
        if (icon == null) return;
        if (row.IsDisposed || ct.IsCancellationRequested) { icon.Dispose(); return; }
        row.Icon = icon;
        row.Invalidate();
    }

    void ArrangeRows()
    {
        float scale = DeviceDpi / 96f;
        int gap = (int)(8 * scale), y = 0;
        int rowH = (int)(76 * scale);
        int count = rows.Count + (more.Visible ? 1 : 0);
        bool scroll = count * (rowH + gap) > list.ClientSize.Height;
        int width = list.ClientSize.Width - (scroll && !list.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0) - (int)(4 * scale);
        int top = list.AutoScrollPosition.Y;
        foreach (var row in rows)
        {
            row.Bounds = new Rectangle(0, y + top, width, rowH);
            y += rowH + gap;
        }
        more.Location = new Point((width - more.Width) / 2, y + top + gap / 2);
    }

    void SetStatus(string text, Color color)
    {
        status.Text = text;
        status.ForeColor = color;
    }

    /// <summary>Updates every row's button to match what's installed and in use.</summary>
    void RefreshRowStates()
    {
        if (IsDisposed) return;
        foreach (var row in rows)
        {
            if (row == installing) continue;
            var installed = app.FindInstalled(row.Pack.Id);
            if (installed == null) row.SetAction("Install", primary: true, enabled: installing == null);
            else if (installed.Library!.Revision < row.Pack.Revision) row.SetAction("Update", primary: true, enabled: installing == null);
            else if (app.IsCurrent(installed)) row.SetAction("In use ✓", primary: false, enabled: false);
            else row.SetAction("Use", primary: false, enabled: true);
        }
    }

    async void OnRowAction(LibraryRow row)
    {
        var installed = app.FindInstalled(row.Pack.Id);
        if (installed != null && installed.Library!.Revision >= row.Pack.Revision)
        {
            app.UsePack(installed);
            return;
        }
        if (installing != null) return;

        installing = row;
        installCts = new CancellationTokenSource();
        RefreshRowStates();
        row.SetAction("Downloading…", primary: false, enabled: false);
        SetStatus($"Installing \"{row.Pack.Name}\"…", Theme.Muted);

        var progress = new Progress<double>(p => { if (!row.IsDisposed) row.SetAction($"Downloading {p:P0}", false, false); });
        string? error = await app.InstallFromLibraryAsync(row.Pack, progress, installCts.Token);

        installing = null;
        installCts = null;
        if (IsDisposed) return;
        if (row.Parent == null) row.Dispose(); // the list was reloaded while it was installing
        RefreshRowStates();
        if (error != null)
        {
            SetStatus(error, Theme.Warning);
            MessageBox.Show(FindForm(), error, "Ambient Typer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            string where = row.Pack.Kind == PackKind.Mouse ? "Mouse" : "Keyboard";
            SetStatus($"Installed \"{row.Pack.Name}\" and switched to it. Find it on the {where} tab.", Theme.Accent);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            app.StateChanged -= RefreshRowStates;
            loadCts?.Cancel();
            installCts?.Cancel();
            debounce.Dispose();
        }
        base.Dispose(disposing);
    }
}
