namespace AmbientTyper;

/// <summary>The installer's and uninstaller's small windows, in the app's own style.</summary>
sealed class SetupWindow : Form
{
    readonly Label status;
    readonly FlatButton primary = new() { Primary = true, Size = new Size(140, 38) };
    readonly FlatButton cancel = new() { Text = "Cancel", Size = new Size(100, 38) };
    readonly Func<IProgress<string>, Task<string?>> work;
    readonly string doneButtonText;
    bool finished;

    // ---------------------------------------------------------------- entry points

    /// <summary>Runs the setup program. With --silent it installs with default options and no window.</summary>
    public static int RunInstall(bool silent)
    {
        Theme.Apply(Theme.DefaultName); // the installer always wears the default (Cafe) look
        string? installed = Installer.InstalledVersion();
        if (silent)
        {
            // A fresh silent install adds a desktop shortcut and doesn't start with Windows; an update keeps
            // whatever the user had.
            bool update = installed != null;
            var options = new Installer.Options(
                DesktopShortcut: !update || Installer.HasDesktopShortcut,
                StartWithWindows: update && Startup.PointsTo(Installer.InstalledExe),
                LaunchWhenDone: false);
            try { Installer.Install(options); return 0; }
            catch { return 1; }
        }

        ApplicationConfiguration.Initialize();
        var desktop = new ToggleSwitch { Checked = installed == null || Installer.HasDesktopShortcut };
        var startup = new ToggleSwitch { Checked = installed == null || Startup.PointsTo(Installer.InstalledExe) };
        var launch = new ToggleSwitch { Checked = true };

        string subtitle = installed == null
            ? $"Version {Installer.Version}. Installs just for you, so no admin rights are needed."
            : installed == Installer.Version
                ? $"Version {installed} is already installed. Install again to repair it."
                : $"Version {installed} is installed. This updates it to {Installer.Version}.";
        string action = installed == null ? "Install" : installed == Installer.Version ? "Reinstall" : "Update";

        var window = new SetupWindow($"{action} Ambient Typer", subtitle, action, "Open", async progress =>
        {
            var options = new Installer.Options(desktop.Checked, startup.Checked, LaunchWhenDone: false);
            try
            {
                await Task.Run(() => Installer.Install(options, progress));
                return null;
            }
            catch (Exception ex)
            {
                return "Setup couldn't finish: " + ex.Message;
            }
        });
        window.AddToggle("Desktop shortcut", "A shortcut on your desktop (one is always added to Start)", desktop);
        window.AddToggle("Start with Windows", "Sounds are ready as soon as you sign in", startup);
        window.AddToggle("Open Ambient Typer when done", "It lives in the system tray by the clock", launch);
        window.AddNote("Your settings and sound packs are kept when you update.");
        window.Done += () =>
        {
            if (!launch.Checked) return;
            LaunchInstalled();
            window.BeginInvoke(window.Close); // straight into the app
        };
        window.DoneClicked += LaunchInstalled;
        Application.Run(window);
        return window.finished ? 0 : 1;
    }

    static void LaunchInstalled()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Installer.InstalledExe)
            {
                UseShellExecute = true, WorkingDirectory = Installer.InstallDir,
            });
        }
        catch { }
    }

    /// <summary>Runs the uninstaller (from Windows' installed-apps list). With --silent it keeps settings and packs.</summary>
    public static int RunUninstall(bool silent)
    {
        Theme.Apply(Theme.DefaultName);
        if (silent)
        {
            Installer.Uninstall(removeSettingsAndPacks: false);
            return 0;
        }

        ApplicationConfiguration.Initialize();
        var removeData = new ToggleSwitch { Checked = false };
        var window = new SetupWindow("Uninstall Ambient Typer?",
            "This removes the app, its shortcuts and its startup entry.", "Uninstall", "Close", async progress =>
            {
                progress.Report("Removing Ambient Typer…");
                try
                {
                    await Task.Run(() => Installer.Uninstall(removeData.Checked));
                    return null;
                }
                catch (Exception ex)
                {
                    return "Couldn't finish uninstalling: " + ex.Message;
                }
            }, doneMessage: "Ambient Typer has been removed.");
        window.AddToggle("Also delete my settings and sound packs", "Leave this off to keep them for a future reinstall", removeData);
        Application.Run(window);
        return window.finished ? 0 : 1;
    }

    // ---------------------------------------------------------------- the window

    readonly Panel options = new() { BackColor = Theme.Bg };
    readonly string doneMessage;
    event Action? Done;
    event Action? DoneClicked;
    int nextRowY;

    SetupWindow(string title, string subtitle, string actionText, string doneButtonText,
        Func<IProgress<string>, Task<string?>> work, string doneMessage = "All set! Ambient Typer is installed.")
    {
        this.work = work;
        this.doneButtonText = doneButtonText;
        this.doneMessage = doneMessage;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = title.TrimEnd('?');
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(540, 300);
        Icon = AppIcon.WindowIcon(Theme.Current);

        Controls.Add(new Label { Text = title, Font = Theme.Title, ForeColor = Theme.Text, BackColor = Theme.Bg, Location = new Point(26, 20), AutoSize = true, UseMnemonic = false });
        Controls.Add(new Label { Text = subtitle, Font = Theme.Body, ForeColor = Theme.Muted, BackColor = Theme.Bg, Location = new Point(30, 64), Size = new Size(490, 40), UseMnemonic = false });

        options.Location = new Point(28, 108);
        options.Size = new Size(484, 0);
        Controls.Add(options);

        status = new Label { Font = Theme.Small, ForeColor = Theme.Muted, BackColor = Theme.Bg, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Size = new Size(260, 38) };
        primary.Text = actionText;
        primary.Click += async (_, _) => await OnPrimary();
        cancel.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { status, primary, cancel });
        ResumeLayout();
        LayoutBottom();
    }

    void AddToggle(string title, string description, ToggleSwitch toggle)
    {
        var card = new CardPanel { Bounds = new Rectangle(0, nextRowY, 484, 62) };
        card.Controls.Add(new Label { Text = title, Font = Theme.Body, ForeColor = Theme.Text, BackColor = Theme.Surface, Location = new Point(16, 11), AutoSize = true, UseMnemonic = false });
        card.Controls.Add(new Label { Text = description, Font = Theme.Small, ForeColor = Theme.Muted, BackColor = Theme.Surface, Location = new Point(16, 33), AutoSize = true, UseMnemonic = false });
        toggle.Location = new Point(422, 19);
        toggle.BackColor = Theme.Surface;
        toggle.AccessibleName = title;
        card.Controls.Add(toggle);
        options.Controls.Add(card);
        nextRowY += 70;
        options.Height = nextRowY;
        LayoutBottom();
    }

    void AddNote(string text)
    {
        options.Controls.Add(new Label { Text = text, Font = Theme.Small, ForeColor = Theme.Faint, BackColor = Theme.Bg, Location = new Point(2, nextRowY), AutoSize = true, UseMnemonic = false });
        nextRowY += 22;
        options.Height = nextRowY;
        LayoutBottom();
    }

    /// <summary>Places the status text and buttons under the options and sizes the window to fit (96-DPI units).</summary>
    void LayoutBottom()
    {
        float s = DeviceDpi / 96f;
        int y = options.Top + options.Height + (int)(18 * s);
        status.Location = new Point((int)(30 * s), y);
        cancel.Location = new Point(options.Right - cancel.Width, y);
        primary.Location = new Point(cancel.Left - primary.Width - (int)(10 * s), y);
        ClientSize = new Size(ClientSize.Width, y + primary.Height + (int)(24 * s));
    }

    async Task OnPrimary()
    {
        if (finished)
        {
            DoneClicked?.Invoke();
            Close();
            return;
        }
        primary.Enabled = cancel.Enabled = options.Enabled = false;
        primary.Text = "Working…";
        var progress = new Progress<string>(text => status.Text = text);
        string? error = await work(progress);
        if (IsDisposed) return;

        if (error != null)
        {
            status.Text = error;
            status.ForeColor = Theme.Warning;
            primary.Text = "Try again";
            primary.Enabled = cancel.Enabled = options.Enabled = true;
            return;
        }

        finished = true;
        status.Text = doneMessage;
        status.ForeColor = Theme.Accent;
        cancel.Text = "Close";
        cancel.Enabled = true;
        Done?.Invoke();
        if (DoneClicked == null)
        {
            primary.Visible = false; // uninstall: just a Close button
        }
        else
        {
            primary.Text = doneButtonText;
            primary.Enabled = true;
            options.Enabled = false;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.UseThemedTitleBar(Handle);
    }
}
