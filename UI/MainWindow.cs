namespace AmbientTyper;

/// <summary>The settings window. Closing it hides it; the app keeps running in the tray.</summary>
sealed class MainWindow : Form
{
    const int TabKeyboard = 0, TabMouse = 1, TabLibrary = 2, TabSettings = 3;

    readonly TrayApp app;
    readonly ToggleSwitch powerSwitch = new() { Size = new Size(52, 28) };
    readonly Label powerLabel;
    readonly TabBar tabs = new("Keyboard", "Mouse", "Get more packs", "Settings");
    readonly Panel keyboardPage, mousePage;
    readonly LibraryBrowser libraryPage;
    readonly SettingsPage settingsPage;

    // keyboard tab
    readonly Label loadingLabel;
    readonly PackGallery gallery = new();
    readonly VolumeSlider volume = new();
    readonly Label volumeValue;
    readonly ToggleSwitch keyUpSwitch = new(), stereoSwitch = new(), startupSwitch = new();
    readonly KeyboardView keyboard = new();
    readonly Label previewHint;

    // mouse tab
    readonly PackGallery mouseGallery = new();
    readonly ToggleSwitch mouseSwitch = new(), mouseUpSwitch = new(), wheelSwitch = new();
    readonly VolumeSlider mouseVolume = new();
    readonly Label mouseVolumeValue;
    readonly MouseView mouseView = new();
    readonly Label mouseHint;

    bool reallyClosing;

    public event Action? HiddenToTray;

    public MainWindow(TrayApp app)
    {
        this.app = app;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Ambient Typer";
        Icon = app.WindowIcon;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(860, 690);
        AllowDrop = true;

        // ----- header -----
        Controls.Add(MakeLabel("Ambient Typer", Theme.Title, Theme.Text, new Point(26, 20), autoSize: true));
        Controls.Add(MakeLabel("Satisfying keyboard and mouse sounds, everywhere you type and click.", Theme.Body, Theme.Muted, new Point(30, 64), autoSize: true));

        powerLabel = MakeLabel("", Theme.BodyBold, Theme.Text, new Point(600, 36), new Size(166, 22));
        powerLabel.TextAlign = ContentAlignment.MiddleRight;
        powerLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        powerSwitch.Location = new Point(780, 33);
        powerSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        powerSwitch.Toggled += on => app.SetEnabled(on);
        powerSwitch.AccessibleName = "All sounds on";
        Controls.Add(powerLabel);
        Controls.Add(powerSwitch);

        tabs.Bounds = new Rectangle(28, 98, 804, 40);
        tabs.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        tabs.SelectedChanged += ShowTab;
        Controls.Add(tabs);

        var pageBounds = new Rectangle(28, 152, 804, 516);
        const AnchorStyles Fill = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        // Vertical positions on the Keyboard and Mouse tabs are set by SplitExtraHeight, so these anchor sideways only.
        const AnchorStyles TopLeft = AnchorStyles.Top | AnchorStyles.Left;
        const AnchorStyles TopStretch = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        // ===== keyboard tab =====
        keyboardPage = new Panel { Bounds = pageBounds, BackColor = Theme.Bg, Anchor = Fill };
        keyboardPage.Controls.Add(MakeLabel("KEYBOARD SOUND PACK", Theme.Section, Theme.Muted, new Point(2, 2), autoSize: true));
        loadingLabel = MakeLabel("Loading custom packs…", Theme.Small, Theme.Muted, new Point(532, 0), new Size(272, 18));
        loadingLabel.TextAlign = ContentAlignment.MiddleRight;
        loadingLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        keyboardPage.Controls.Add(loadingLabel);

        gallery.Bounds = new Rectangle(0, 24, 804, 190);
        gallery.Anchor = TopStretch;
        gallery.PackChosen += p => app.SelectPack(p);
        keyboardPage.Controls.Add(gallery);
        var keyboardButtons = AddPackButtons(keyboardPage, PackKind.Keyboard);

        var settingsCard = new CardPanel { Bounds = new Rectangle(0, 282, 370, 230), Anchor = TopLeft };
        settingsCard.Controls.Add(MakeLabel("Volume", Theme.BodyBold, Theme.Text, new Point(18, 16), autoSize: true, back: Theme.Surface));
        volumeValue = MakeLabel("", Theme.Body, Theme.Muted, new Point(282, 16), new Size(70, 20), back: Theme.Surface);
        volumeValue.TextAlign = ContentAlignment.TopRight;
        settingsCard.Controls.Add(volumeValue);
        volume.Bounds = new Rectangle(10, 42, 350, 26);
        volume.BackColor = Theme.Surface;
        volume.AccessibleName = "Volume";
        volume.ValueChanged += v => { volumeValue.Text = $"{Math.Round(v * 100)}%"; app.SetVolume(v, preview: false); };
        volume.ValueCommitted += v => app.SetVolume(v, preview: true);
        settingsCard.Controls.Add(volume);

        AddToggleRow(settingsCard, 84, "Key release sounds", "A softer sound when keys come back up", keyUpSwitch, app.SetKeyUpSounds);
        AddToggleRow(settingsCard, 130, "Stereo spread", "Left-hand keys sound from the left", stereoSwitch, app.SetStereoSpread);
        AddToggleRow(settingsCard, 176, "Start with Windows", "Launch quietly into the tray", startupSwitch, app.SetStartWithWindows);
        keyboardPage.Controls.Add(settingsCard);

        var previewCard = new CardPanel { Bounds = new Rectangle(386, 282, 418, 230), Anchor = TopStretch };
        previewCard.Controls.Add(MakeLabel("Live preview", Theme.BodyBold, Theme.Text, new Point(18, 16), autoSize: true, back: Theme.Surface));
        previewHint = MakeLabel("", Theme.Small, Theme.Muted, new Point(18, 38), new Size(382, 18), back: Theme.Surface);
        previewHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        previewCard.Controls.Add(previewHint);
        keyboard.Bounds = new Rectangle(18, 68, 382, 140);
        keyboard.Anchor = Fill;
        previewCard.Controls.Add(keyboard);
        keyboardPage.Controls.Add(previewCard);
        SplitExtraHeight(keyboardPage, gallery, keyboardButtons, settingsCard, previewCard);
        Controls.Add(keyboardPage);

        // ===== mouse tab =====
        mousePage = new Panel { Bounds = pageBounds, BackColor = Theme.Bg, Visible = false, Anchor = Fill };
        mousePage.Controls.Add(MakeLabel("MOUSE SOUND PACK", Theme.Section, Theme.Muted, new Point(2, 2), autoSize: true));
        mouseGallery.Bounds = new Rectangle(0, 24, 804, 190);
        mouseGallery.Anchor = TopStretch;
        mouseGallery.PackChosen += p => app.SelectMousePack(p);
        mousePage.Controls.Add(mouseGallery);
        var mouseButtons = AddPackButtons(mousePage, PackKind.Mouse);

        var mouseCard = new CardPanel { Bounds = new Rectangle(0, 282, 370, 230), Anchor = TopLeft };
        AddToggleRow(mouseCard, 14, "Mouse click sounds", "Play a sound when you click", mouseSwitch, app.SetMouseEnabled);
        mouseCard.Controls.Add(MakeLabel("Mouse volume", Theme.Body, Theme.Text, new Point(18, 66), autoSize: true, back: Theme.Surface));
        mouseVolumeValue = MakeLabel("", Theme.Body, Theme.Muted, new Point(282, 66), new Size(70, 20), back: Theme.Surface);
        mouseVolumeValue.TextAlign = ContentAlignment.TopRight;
        mouseCard.Controls.Add(mouseVolumeValue);
        mouseVolume.Bounds = new Rectangle(10, 90, 350, 26);
        mouseVolume.BackColor = Theme.Surface;
        mouseVolume.AccessibleName = "Mouse volume";
        mouseVolume.ValueChanged += v => { mouseVolumeValue.Text = $"{Math.Round(v * 100)}%"; app.SetMouseVolume(v, preview: false); };
        mouseVolume.ValueCommitted += v => app.SetMouseVolume(v, preview: true);
        mouseCard.Controls.Add(mouseVolume);
        AddToggleRow(mouseCard, 130, "Button release sounds", "A softer click when buttons come back up", mouseUpSwitch, app.SetMouseUpSounds);
        AddToggleRow(mouseCard, 176, "Scroll wheel sounds", "A tiny tick for each notch you scroll", wheelSwitch, app.SetMouseWheelSounds);
        mousePage.Controls.Add(mouseCard);

        var mousePreview = new CardPanel { Bounds = new Rectangle(386, 282, 418, 230), Anchor = TopStretch };
        mousePreview.Controls.Add(MakeLabel("Live preview", Theme.BodyBold, Theme.Text, new Point(18, 16), autoSize: true, back: Theme.Surface));
        mouseHint = MakeLabel("", Theme.Small, Theme.Muted, new Point(18, 38), new Size(382, 18), back: Theme.Surface);
        mouseHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        mousePreview.Controls.Add(mouseHint);
        mouseView.Bounds = new Rectangle(18, 64, 382, 150);
        mouseView.Anchor = Fill;
        mousePreview.Controls.Add(mouseView);
        mousePage.Controls.Add(mousePreview);
        SplitExtraHeight(mousePage, mouseGallery, mouseButtons, mouseCard, mousePreview);
        Controls.Add(mousePage);

        // ===== library tab =====
        libraryPage = new LibraryBrowser(app) { Bounds = pageBounds, Visible = false, Anchor = Fill };
        Controls.Add(libraryPage);

        // ===== settings tab =====
        settingsPage = new SettingsPage(app) { Bounds = pageBounds, Visible = false, Anchor = Fill };
        Controls.Add(settingsPage);

        ResumeLayout();

        EnableDropEverywhere(this);
        app.StateChanged += Refresh;
        app.KeyActivity += OnKeyActivity;
        app.MouseActivity += OnMouseActivity;
        Refresh();
    }

    /// <summary>
    /// When the window is taller than designed, gives half the extra height to the pack gallery and half to the
    /// cards below it (so the live preview grows too). The button row sits between them.
    /// </summary>
    static void SplitExtraHeight(Panel page, Control gallery, Control[] buttonRow, Control leftCard, Control rightCard)
    {
        page.Resize += (_, _) =>
        {
            float s = page.DeviceDpi / 96f;
            int extra = Math.Max(0, page.Height - (int)(516 * s));
            gallery.Height = (int)(190 * s) + extra / 2;
            int buttonsTop = gallery.Bottom + (int)(14 * s);
            foreach (var c in buttonRow) c.Top = buttonsTop;
            int cardsTop = buttonsTop + (int)(54 * s);
            int cardsHeight = Math.Max((int)(230 * s), page.Height - cardsTop - (int)(4 * s));
            leftCard.SetBounds(leftCard.Left, cardsTop, leftCard.Width, cardsHeight);
            rightCard.SetBounds(rightCard.Left, cardsTop, rightCard.Width, cardsHeight);
        };
    }

    Control[] AddPackButtons(Panel page, PackKind kind)
    {
        const AnchorStyles TopLeft = AnchorStyles.Top | AnchorStyles.Left;
        var browse = new FlatButton { Text = "Get more packs", Primary = true, Bounds = new Rectangle(0, 228, 146, 34), Anchor = TopLeft };
        browse.Click += (_, _) => OpenLibrary(kind);
        var import = new FlatButton { Text = "Import .zip…", Bounds = new Rectangle(156, 228, 120, 34), Anchor = TopLeft };
        import.Click += (_, _) => BrowseForPack(kind);
        var openFolder = new FlatButton { Text = "Open folder", Bounds = new Rectangle(286, 228, 116, 34), Anchor = TopLeft };
        openFolder.Click += (_, _) => app.OpenSoundsFolder(kind);
        var reload = new FlatButton { Text = "Reload", Bounds = new Rectangle(412, 228, 84, 34), Anchor = TopLeft };
        reload.Click += async (_, _) => await ReloadAsync();
        var hint = MakeLabel("Tip: drop a pack .zip or a folder of sounds onto this window.", Theme.Small, Theme.Faint,
            new Point(506, 228), new Size(298, 34));
        hint.TextAlign = ContentAlignment.MiddleRight;
        hint.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        var row = new Control[] { browse, import, openFolder, reload, hint };
        page.Controls.AddRange(row);
        return row;
    }

    static Label MakeLabel(string text, Font font, Color color, Point location, Size? size = null, bool autoSize = false, Color? back = null)
    {
        var label = new Label
        {
            Text = text, Font = font, ForeColor = color, BackColor = back ?? Theme.Bg,
            Location = location, AutoSize = autoSize, UseMnemonic = false,
        };
        if (size is { } s) label.Size = s;
        return label;
    }

    static void AddToggleRow(Control parent, int y, string title, string description, ToggleSwitch toggle, Action<bool> onToggle)
    {
        parent.Controls.Add(MakeLabel(title, Theme.Body, Theme.Text, new Point(18, y), autoSize: true, back: Theme.Surface));
        parent.Controls.Add(MakeLabel(description, Theme.Small, Theme.Muted, new Point(18, y + 21), autoSize: true, back: Theme.Surface));
        toggle.Location = new Point(308, y + 6);
        toggle.BackColor = Theme.Surface;
        toggle.AccessibleName = title;
        toggle.Toggled += onToggle;
        parent.Controls.Add(toggle);
    }

    void ShowTab(int index)
    {
        keyboardPage.Visible = index == TabKeyboard;
        mousePage.Visible = index == TabMouse;
        libraryPage.Visible = index == TabLibrary;
        settingsPage.Visible = index == TabSettings;
        if (index == TabLibrary) libraryPage.Activate();
    }

    /// <summary>The tab being shown (used to reopen the same tab after a theme change).</summary>
    public int SelectedTab
    {
        get => tabs.SelectedIndex;
        set => tabs.SelectedIndex = value;
    }

    void OpenLibrary(PackKind kind)
    {
        tabs.SelectedIndex = TabLibrary;
        libraryPage.Activate(kind);
    }

    new void Refresh()
    {
        if (IsDisposed) return;
        var s = app.Settings;
        var pack = app.CurrentPack;
        var mouse = app.CurrentMousePack;

        powerSwitch.Checked = s.Enabled;
        powerLabel.Text = s.Enabled ? "Sounds on" : "Muted";
        powerLabel.ForeColor = s.Enabled ? Theme.Text : Theme.Muted;
        loadingLabel.Visible = app.IsLoadingPacks || app.IsFetchingDefaults;
        loadingLabel.Text = app.IsFetchingDefaults ? "Downloading default packs…" : "Loading custom packs…";

        // keyboard
        gallery.SetPacks(app.Packs, pack);
        if (!volume.IsDragging) volume.Value = s.Volume;
        volumeValue.Text = $"{Math.Round(s.Volume * 100)}%";
        keyUpSwitch.Checked = s.KeyUpSounds;
        stereoSwitch.Checked = s.StereoSpread;
        startupSwitch.Checked = app.StartWithWindows;
        keyboard.Pack = pack;
        previewHint.Text = !s.Enabled
            ? "Sounds are muted. Flip the switch at the top to turn them back on."
            : pack.PerKey.Count > 0
                ? "Keys with a dot have their own recorded sound. Others borrow one."
                : "Press any key, anywhere. You'll see it here and hear it everywhere.";

        // mouse
        mouseGallery.SetPacks(app.MousePacks, mouse);
        mouseSwitch.Checked = s.MouseEnabled;
        if (!mouseVolume.IsDragging) mouseVolume.Value = s.MouseVolume;
        mouseVolumeValue.Text = $"{Math.Round(s.MouseVolume * 100)}%";
        mouseUpSwitch.Checked = s.MouseUpSounds;
        wheelSwitch.Checked = s.MouseWheelSounds;
        mouseView.Pack = mouse;
        mouseHint.Text = !s.Enabled
            ? "Sounds are muted. Flip the switch at the top to turn them back on."
            : !s.MouseEnabled
                ? "Mouse sounds are off. Turn on \"Mouse click sounds\" to hear them."
                : mouse.PerKey.Count > 0
                    ? "Click and scroll anywhere. Dots mark buttons with their own sound."
                    : "Click and scroll anywhere. You'll see it here and hear it everywhere.";
    }

    void OnKeyActivity(KeyInfo key, bool down)
    {
        if (!Visible || WindowState == FormWindowState.Minimized || !keyboardPage.Visible) return;
        if (KeyCodes.FromKey(key) is not { } code) return;
        if (down) keyboard.Press(code); else keyboard.Release(code);
    }

    void OnMouseActivity(string code, bool down)
    {
        if (!Visible || WindowState == FormWindowState.Minimized || !mousePage.Visible) return;
        mouseView.Activity(code, down);
    }

    // ----- importing -----

    PackKind CurrentKind => mousePage.Visible ? PackKind.Mouse : PackKind.Keyboard;

    void BrowseForPack(PackKind kind)
    {
        using var dialog = new OpenFileDialog
        {
            Title = kind == PackKind.Mouse ? "Import a mouse sound pack" : "Import a keyboard sound pack",
            Filter = "Sound packs (*.zip)|*.zip|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) _ = ImportAsync(dialog.FileName, kind);
    }

    async Task ImportAsync(string path, PackKind kind)
    {
        UseWaitCursor = true;
        try
        {
            string? error = await app.ImportPackAsync(path, kind);
            if (error != null) MessageBox.Show(this, error, "Ambient Typer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else
            {
                // Mechvibes mouse packs are recognised automatically, so jump to whichever tab it landed on.
                tabs.SelectedIndex = app.LastInstalled?.Kind == PackKind.Mouse ? TabMouse : TabKeyboard;
                (tabs.SelectedIndex == TabMouse ? mouseGallery : gallery).ScrollToSelected();
            }
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    async Task ReloadAsync()
    {
        UseWaitCursor = true;
        try
        {
            var errors = await app.ReloadPacksAsync(announce: false);
            if (errors.Count > 0)
                MessageBox.Show(this, "Some packs couldn't be loaded:\n\n" + string.Join("\n", errors), "Ambient Typer",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    void EnableDropEverywhere(Control root)
    {
        root.AllowDrop = true;
        root.DragEnter += OnDragEnter;
        root.DragDrop += OnDragDrop;
        foreach (Control child in root.Controls) EnableDropEverywhere(child);
    }

    static string? DroppedPack(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } paths) return null;
        string p = paths[0];
        return Directory.Exists(p) || p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? p : null;
    }

    void OnDragEnter(object? sender, DragEventArgs e) => e.Effect = DroppedPack(e) != null ? DragDropEffects.Copy : DragDropEffects.None;

    void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (DroppedPack(e) is { } path) _ = ImportAsync(path, CurrentKind);
    }

    // ----- window behaviour -----

    public void ShowAndActivate()
    {
        Refresh();
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    public void CloseForReal()
    {
        reallyClosing = true;
        Close();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.UseThemedTitleBar(Handle);
    }

    float Scale96 => DeviceDpi / 96f;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // The designed size is the smallest; the window can grow to about half as big again.
        var min = SizeFromClientSize(new Size((int)(860 * Scale96), (int)(690 * Scale96)));
        MinimumSize = min;
        MaximumSize = new Size((int)(min.Width * 1.6), (int)(min.Height * 1.5));
        var s = app.Settings;
        if (s.WindowWidth > 0 && s.WindowHeight > 0)
            ClientSize = new Size((int)(s.WindowWidth * Scale96), (int)(s.WindowHeight * Scale96));
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        app.SaveWindowSize((int)(ClientSize.Width / Scale96), (int)(ClientSize.Height / Scale96));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!reallyClosing && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            app.StateChanged -= Refresh;
            app.KeyActivity -= OnKeyActivity;
            app.MouseActivity -= OnMouseActivity;
        }
        base.Dispose(disposing);
    }
}
