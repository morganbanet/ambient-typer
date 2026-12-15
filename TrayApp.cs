using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AmbientTyper;

/// <summary>
/// The app's controller: owns the settings, audio engine, keyboard hook, sound packs and tray icon.
/// The settings window and the tray menu both read state from here and change it through the public methods.
/// </summary>
sealed class TrayApp : ApplicationContext
{
    public static readonly int[] VolumeSteps = { 10, 25, 40, 50, 65, 80, 100 };
    const long MinMsBetweenPresses = 5; // guards against floods of injected key events

    readonly Settings settings = Settings.Load();
    readonly AudioEngine audio = new();
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu = new();
    readonly Control invoker = new();
    readonly System.Windows.Forms.Timer rehookTimer = new() { Interval = 5 * 60 * 1000 };
    readonly Random rng = new();
    Icon iconOn = null!, iconOff = null!, windowIcon = null!;
    readonly Font boldFont;
    readonly EventWaitHandle showSignal;
    readonly EventWaitHandle? exitSignal;
    volatile bool exiting;

    const long MinMsBetweenWheelTicks = 30; // smooth-scrolling wheels and touchpads fire very fast
    const float MousePan = 0.35f;          // with stereo spread on, the mouse sits to the right of the keyboard

    List<SoundPack> packs;
    List<SoundPack> mousePacks;
    SoundPack pack;
    SoundPack mousePack;
    KeyboardHook? hook;
    MouseHook? mouseHook;
    MainWindow? window;
    long lastPressAt, lastWheelAt;

    /// <summary>Raised (on the UI thread) whenever anything the UI shows has changed.</summary>
    public event Action? StateChanged;
    /// <summary>Raised for every key press (true) and release (false), for the live preview.</summary>
    public event Action<KeyInfo, bool>? KeyActivity;
    /// <summary>Raised for every mouse button press/release and wheel tick, for the live preview.</summary>
    public event Action<string, bool>? MouseActivity;

    public Settings Settings => settings;
    /// <summary>Keyboard packs.</summary>
    public IReadOnlyList<SoundPack> Packs => packs;
    public IReadOnlyList<SoundPack> MousePacks => mousePacks;
    public SoundPack CurrentPack => pack;
    public SoundPack CurrentMousePack => mousePack;
    public bool StartWithWindows => Startup.IsEnabled;
    public bool IsLoadingPacks { get; private set; }
    /// <summary>The pack most recently imported or installed from the library.</summary>
    public SoundPack? LastInstalled { get; private set; }
    /// <summary>The window/taskbar icon in the current theme.</summary>
    public Icon WindowIcon => windowIcon;

    public TrayApp(EventWaitHandle showSignal, EventWaitHandle? exitSignal = null, bool showWindow = false)
    {
        this.showSignal = showSignal;
        this.exitSignal = exitSignal;
        if (!settings.LegacyPacksCopied && CustomPacks.CopyLegacyPacks())
        {
            settings.LegacyPacksCopied = true;
            settings.Save();
        }
        invoker.CreateControl();
        audio.Volume = 1f; // keyboard and mouse volumes are applied per sound
        Theme.Apply(settings.ThemeName);
        BuildIcons();
        if (!File.Exists(AmbientTyper.AppIcon.ShortcutIconPath)) AmbientTyper.AppIcon.WriteShortcutIcon(Theme.Current, refreshExplorer: false);

        // Built-in packs are ready instantly; custom packs (which may need decoding) load in the background.
        packs = BuiltInPacks.All.ToList();
        mousePacks = BuiltInPacks.Mouse.ToList();
        pack = FindSavedPack();
        mousePack = FindSavedMousePack();

        boldFont = new Font(menu.Font, FontStyle.Bold);
        tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        menu.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        BuildMenu();
        UpdateTray();

        InstallHook();
        // Windows silently drops low-level hooks that ever respond too slowly (e.g. under heavy load),
        // so refresh ours periodically and whenever the session is unlocked.
        rehookTimer.Tick += (_, _) => InstallHook();
        rehookTimer.Start();
        SystemEvents.SessionSwitch += OnSessionSwitch;

        // Launching the exe again while we're running brings the window up; the installer asks us to quit.
        new Thread(() =>
        {
            try
            {
                var handles = exitSignal == null ? new WaitHandle[] { showSignal } : new WaitHandle[] { showSignal, exitSignal };
                while (!exiting)
                {
                    int which = WaitHandle.WaitAny(handles);
                    if (exiting) break;
                    if (which == 0) invoker.BeginInvoke(ShowWindow);
                    else { invoker.BeginInvoke(Quit); break; }
                }
            }
            catch { } // handle closed during shutdown
        }) { IsBackground = true, Name = "Show signal" }.Start();

        _ = LoadPacksAsync();
        Startup.UpgradeEntry();

        if (!settings.Welcomed)
        {
            settings.Welcomed = true;
            settings.Save();
            showWindow = true;
        }
        if (showWindow) ShowWindow();
    }

    // ---------- keyboard → sound ----------

    void InstallHook()
    {
        hook?.Dispose();
        hook = null;
        try
        {
            hook = new KeyboardHook();
            hook.KeyDown += OnKeyDown;
            hook.KeyUp += OnKeyUp;
        }
        catch (Exception ex)
        {
            tray.ShowBalloonTip(5000, "Ambient Typer", "Couldn't listen to the keyboard: " + ex.Message, ToolTipIcon.Error);
        }

        mouseHook?.Dispose();
        mouseHook = null;
        try
        {
            mouseHook = new MouseHook();
            mouseHook.Button += OnMouseButton;
        }
        catch (Exception ex)
        {
            tray.ShowBalloonTip(5000, "Ambient Typer", "Couldn't listen to the mouse: " + ex.Message, ToolTipIcon.Error);
        }
    }

    void OnMouseButton(string code, bool down)
    {
        MouseActivity?.Invoke(code, down);
        if (!settings.Enabled || !settings.MouseEnabled) return;
        if (settings.ExcludeMouseToo && AppFilter.IsExcluded(AppFilter.AppUnderCursor(), settings.ExcludedApps)) return;

        if (code.StartsWith("MouseWheel", StringComparison.Ordinal))
        {
            if (!settings.MouseWheelSounds) return;
            long now = Environment.TickCount64;
            if (now - lastWheelAt < MinMsBetweenWheelTicks) return;
            lastWheelAt = now;
        }
        else if (!down && !settings.MouseUpSounds) return;

        var clip = mousePack.PickMouse(code, down, rng);
        if (clip != null) PlayAt(clip, mousePack.Gain * settings.MouseVolume, settings.StereoSpread ? MousePan : 0f, mousePack.RandomVariation);
    }

    void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            InstallHook();
    }

    void OnKeyDown(KeyInfo key)
    {
        KeyActivity?.Invoke(key, true);
        if (!settings.Enabled || TypingIntoExcludedApp()) return;
        long now = Environment.TickCount64;
        if (now - lastPressAt < MinMsBetweenPresses) return;
        lastPressAt = now;

        var clip = pack.PickDown(key, rng);
        if (clip != null) Play(clip, key.Vk, pack.Gain);
    }

    void OnKeyUp(KeyInfo key)
    {
        KeyActivity?.Invoke(key, false);
        if (!settings.Enabled || !settings.KeyUpSounds || TypingIntoExcludedApp()) return;
        var clip = pack.PickUp(key, rng);
        if (clip != null) Play(clip, key.Vk, pack.Gain);
    }

    bool TypingIntoExcludedApp() =>
        settings.ExcludedApps.Count > 0 && AppFilter.IsExcluded(AppFilter.ForegroundApp(), settings.ExcludedApps);

    void Play(float[] clip, int vk, float gain) =>
        PlayAt(clip, gain * settings.Volume, settings.StereoSpread ? KeyLayout.Pan(vk) : 0f, pack.RandomVariation);

    void PlayAt(float[] clip, float gain, float pan, bool vary)
    {
        if (!vary)
        {
            audio.Play(clip, gain, 1f, pan); // exactly as recorded
            return;
        }
        // Tiny random variation in loudness and pitch keeps repeated keys from sounding like a machine gun.
        float g = gain * (float)(0.88 + rng.NextDouble() * 0.24);
        float pitch = 1f + (float)((rng.NextDouble() * 2 - 1) * 0.03);
        audio.Play(clip, g, pitch, pan);
    }

    public void Preview()
    {
        var clip = pack.PickDown(KeyKind.Key, rng);
        if (clip != null) audio.Play(clip, pack.Gain * settings.Volume, 1f, 0f);
    }

    public void PreviewMouse()
    {
        var clip = mousePack.PickMouse("MouseLeft", true, rng);
        if (clip != null) audio.Play(clip, mousePack.Gain * settings.MouseVolume, 1f, 0f);
    }

    // ---------- state changes (called by the window and the tray menu) ----------

    public void SetEnabled(bool enabled)
    {
        settings.Enabled = enabled;
        settings.Save();
        Changed();
        if (enabled) Preview();
    }

    public void SelectPack(SoundPack p)
    {
        pack = p;
        settings.Pack = p.Name;
        settings.Save();
        Changed();
        Preview();
    }

    public void SetVolume(float volume, bool preview)
    {
        settings.Volume = Math.Clamp(volume, 0f, 1f);
        settings.Save();
        Changed();
        if (preview) Preview();
    }

    public void SetKeyUpSounds(bool on) { settings.KeyUpSounds = on; settings.Save(); Changed(); }

    public void SetStereoSpread(bool on) { settings.StereoSpread = on; settings.Save(); Changed(); }

    public void SetStartWithWindows(bool on)
    {
        try { Startup.Set(on); }
        catch (Exception ex) { MessageBox.Show("Couldn't change the startup setting: " + ex.Message, "Ambient Typer"); }
        Changed();
    }

    // ----- settings tab -----

    public void SetTheme(string name)
    {
        if (name == Theme.Current.Name) return;
        settings.ThemeName = name;
        settings.Save();
        Theme.Apply(name);
        var old = (iconOn, iconOff, windowIcon);
        BuildIcons();
        UpdateTray();
        RebuildWindow();
        old.iconOn.Dispose(); old.iconOff.Dispose(); old.windowIcon.Dispose();
        // Start menu / desktop shortcuts use this file, so they follow the theme too.
        AmbientTyper.AppIcon.WriteShortcutIcon(Theme.Current, refreshExplorer: Installer.InstalledVersion() != null);
    }

    void BuildIcons()
    {
        iconOn = AmbientTyper.AppIcon.TrayIcon(Theme.Current, muted: false);
        iconOff = AmbientTyper.AppIcon.TrayIcon(Theme.Current, muted: true);
        windowIcon = AmbientTyper.AppIcon.WindowIcon(Theme.Current);
    }

    /// <summary>Adds an app (by its exe path) to the excluded list. Returns false if it was already there.</summary>
    public bool AddExcludedApp(string exePath)
    {
        string exe = Path.GetFileName(exePath);
        if (settings.ExcludedApps.Any(a => a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) return false;
        settings.ExcludedApps.Add(new ExcludedApp(exe, AppFilter.DisplayName(exePath), exePath));
        settings.ExcludedApps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        settings.Save();
        Changed();
        return true;
    }

    public void RemoveExcludedApp(string exe)
    {
        settings.ExcludedApps.RemoveAll(a => a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
        settings.Save();
        Changed();
    }

    public void SetExcludeMouseToo(bool on) { settings.ExcludeMouseToo = on; settings.Save(); Changed(); }

    public void SaveWindowSize(int width, int height)
    {
        settings.WindowWidth = width;
        settings.WindowHeight = height;
        settings.Save();
    }

    // ----- mouse -----

    public void SetMouseEnabled(bool on)
    {
        settings.MouseEnabled = on;
        settings.Save();
        Changed();
        if (on) PreviewMouse();
    }

    public void SelectMousePack(SoundPack p)
    {
        mousePack = p;
        settings.MousePack = p.Name;
        settings.Save();
        Changed();
        PreviewMouse();
    }

    public void SetMouseVolume(float volume, bool preview)
    {
        settings.MouseVolume = Math.Clamp(volume, 0f, 1f);
        settings.Save();
        Changed();
        if (preview) PreviewMouse();
    }

    public void SetMouseUpSounds(bool on) { settings.MouseUpSounds = on; settings.Save(); Changed(); }

    public void SetMouseWheelSounds(bool on) { settings.MouseWheelSounds = on; settings.Save(); Changed(); }

    // ----- packs -----

    SoundPack FindSavedPack() => packs.FirstOrDefault(p => p.Name == settings.Pack) ?? packs[0];
    SoundPack FindSavedMousePack() => mousePacks.FirstOrDefault(p => p.Name == settings.MousePack) ?? mousePacks[0];

    /// <summary>The installed pack that came from the given library pack, if any.</summary>
    public SoundPack? FindInstalled(string libraryId) =>
        packs.Concat(mousePacks).FirstOrDefault(p => p.Library?.Id == libraryId);

    public bool IsCurrent(SoundPack p) => p == pack || p == mousePack;

    /// <summary>True while the default packs are being downloaded on first run.</summary>
    public bool IsFetchingDefaults { get; private set; }

    async Task LoadPacksAsync()
    {
        await ReloadPacksAsync(announce: false);
        await FetchMissingDefaultsAsync();
    }

    /// <summary>
    /// Downloads the default packs (Cherry MX Brown and Wooden) if they're still the chosen packs but aren't
    /// installed yet, which is the case on first run. Quiet: no previews, no messages. If it fails (offline, say),
    /// the built-in packs keep playing and it tries again next launch.
    /// </summary>
    async Task FetchMissingDefaultsAsync()
    {
        var wanted = new List<string>();
        if (settings.Pack == DefaultPacks.KeyboardName && pack.Name != DefaultPacks.KeyboardName && FindInstalled(DefaultPacks.KeyboardId) == null)
            wanted.Add(DefaultPacks.KeyboardId);
        if (settings.MousePack == DefaultPacks.MouseName && mousePack.Name != DefaultPacks.MouseName && FindInstalled(DefaultPacks.MouseId) == null)
            wanted.Add(DefaultPacks.MouseId);
        if (wanted.Count == 0) return;

        IsFetchingDefaults = true;
        Changed();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            foreach (string id in wanted)
            {
                string? zip = null;
                try
                {
                    var lp = await LibraryClient.GetAsync(id, cts.Token);
                    zip = await LibraryClient.DownloadAsync(lp, null, cts.Token);
                    var info = new LibraryInfo(lp.Id, lp.Revision, lp.Name, lp.Author, lp.License, lp.PageUrl);
                    await Task.Run(() => CustomPacks.Install(zip, lp.Kind, lp.Name, info, null), cts.Token);
                }
                catch { } // try again next launch
                finally
                {
                    if (zip != null) try { File.Delete(zip); } catch { }
                }
            }
        }
        finally
        {
            IsFetchingDefaults = false;
            await ReloadPacksAsync(announce: false); // picks the saved (default) packs up by name
        }
    }

    /// <summary>Re-scans the sounds folder. Returns the problems found with individual packs.</summary>
    public async Task<List<string>> ReloadPacksAsync(bool announce)
    {
        IsLoadingPacks = true;
        Changed();
        var errors = new List<string>();
        var custom = await Task.Run(() => CustomPacks.Load(errors));

        packs = BuiltInPacks.All.Concat(custom.Where(p => p.Kind == PackKind.Keyboard)).ToList();
        mousePacks = BuiltInPacks.Mouse.Concat(custom.Where(p => p.Kind == PackKind.Mouse)).ToList();
        // A reloaded custom pack is matched by its folder; otherwise go by the saved name. (At startup the
        // current pack may only be a stand-in until the saved custom pack has loaded.)
        pack = packs.FirstOrDefault(p => p.FolderPath != null && p.FolderPath == pack.FolderPath) ?? FindSavedPack();
        mousePack = mousePacks.FirstOrDefault(p => p.FolderPath != null && p.FolderPath == mousePack.FolderPath) ?? FindSavedMousePack();
        IsLoadingPacks = false;
        Changed();

        if (announce)
        {
            int count = custom.Count;
            string text = count == 0 ? "No custom packs found in the sounds folder." : $"Found {count} custom pack{(count == 1 ? "" : "s")}.";
            if (errors.Count > 0) text += "\nSkipped: " + string.Join("; ", errors);
            tray.ShowBalloonTip(4000, "Sound packs reloaded", text, errors.Count > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        return errors;
    }

    /// <summary>Installs a pack from a .zip or folder and selects it. Returns an error message, or null on success.</summary>
    public async Task<string?> ImportPackAsync(string path, PackKind kind)
    {
        string folder;
        try
        {
            folder = await Task.Run(() => CustomPacks.Install(path, kind));
        }
        catch (Exception ex)
        {
            return "Couldn't import that pack: " + ex.Message;
        }
        return await SelectInstalledAsync(folder, deleteIfBroken: true);
    }

    /// <summary>Downloads a pack from the Mechvibes library, installs (or updates) it and selects it.</summary>
    public async Task<string?> InstallFromLibraryAsync(LibraryPack lp, IProgress<double>? progress, CancellationToken ct)
    {
        string? zip = null;
        try
        {
            zip = await LibraryClient.DownloadAsync(lp, progress, ct);
            var existing = FindInstalled(lp.Id);
            var info = new LibraryInfo(lp.Id, lp.Revision, lp.Name, lp.Author, lp.License, lp.PageUrl);
            string folder = await Task.Run(() => CustomPacks.Install(zip, lp.Kind, lp.Name, info, existing?.FolderPath), ct);
            return await SelectInstalledAsync(folder, deleteIfBroken: existing == null);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HttpRequestException ex)
        {
            return "Couldn't download the pack: " + ex.Message;
        }
        catch (Exception ex)
        {
            return "Couldn't install the pack: " + ex.Message;
        }
        finally
        {
            if (zip != null) try { File.Delete(zip); } catch { }
        }
    }

    async Task<string?> SelectInstalledAsync(string folder, bool deleteIfBroken)
    {
        var errors = await ReloadPacksAsync(announce: false);
        bool Match(SoundPack p) => string.Equals(p.FolderPath, folder, StringComparison.OrdinalIgnoreCase);
        var installed = packs.FirstOrDefault(Match) ?? mousePacks.FirstOrDefault(Match);
        if (installed == null)
        {
            string name = Path.GetFileName(folder);
            string reason = errors.FirstOrDefault(e => e.StartsWith(name + ":")) ?? "no usable sounds found";
            if (deleteIfBroken)
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
            }
            return "That pack couldn't be loaded: " + reason;
        }
        LastInstalled = installed;
        UsePack(installed);
        return null;
    }

    public void UsePack(SoundPack p)
    {
        if (p.Kind == PackKind.Mouse) SelectMousePack(p); else SelectPack(p);
    }

    public void OpenSoundsFolder(PackKind kind = PackKind.Keyboard)
    {
        try
        {
            CustomPacks.EnsureFolderWithReadme();
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{CustomPacks.FolderFor(kind)}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("Couldn't open the sounds folder: " + ex.Message, "Ambient Typer");
        }
    }

    public void OpenUrl(string url)
    {
        if (!url.StartsWith(LibraryClient.Base + "/", StringComparison.Ordinal)) return; // only our own library pages
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    public void ShowWindow()
    {
        if (exiting) return;
        if (window == null || window.IsDisposed)
        {
            window = new MainWindow(this);
            window.HiddenToTray += OnWindowHiddenToTray;
        }
        window.ShowAndActivate();
    }

    /// <summary>Recreates the open window (after a theme change) in the same place, on the same tab.</summary>
    void RebuildWindow()
    {
        if (window == null || window.IsDisposed) return;
        var old = window;
        bool visible = old.Visible;
        var bounds = old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds;
        int tab = old.SelectedTab;

        window = new MainWindow(this) { StartPosition = FormStartPosition.Manual, Bounds = bounds };
        window.HiddenToTray += OnWindowHiddenToTray;
        window.SelectedTab = tab;
        if (visible) window.ShowAndActivate();
        old.HiddenToTray -= OnWindowHiddenToTray;
        old.CloseForReal();
    }

    void OnWindowHiddenToTray()
    {
        if (settings.TrayHintShown) return;
        settings.TrayHintShown = true;
        settings.Save();
        tray.ShowBalloonTip(4000, "Still running",
            "Ambient Typer keeps playing sounds from the system tray. Click the tray icon to open it again.", ToolTipIcon.Info);
    }

    public void Quit() => ExitThread();

    void Changed()
    {
        UpdateTray();
        StateChanged?.Invoke();
    }

    void UpdateTray()
    {
        tray.Icon = settings.Enabled ? iconOn : iconOff;
        string text = $"Ambient Typer — {pack.Name}{(settings.Enabled ? "" : " (muted)")}";
        tray.Text = text.Length > 127 ? text[..127] : text;
    }

    // ---------- tray menu ----------

    void BuildMenu()
    {
        menu.Items.Clear();

        menu.Items.Add(Item("Open Ambient Typer", ShowWindow, font: boldFont));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Sounds on", () => SetEnabled(!settings.Enabled), settings.Enabled));
        menu.Items.Add(Item("Mouse click sounds", () => SetMouseEnabled(!settings.MouseEnabled), settings.MouseEnabled));

        var packMenu = new ToolStripMenuItem("Sound pack");
        foreach (var p in packs)
            packMenu.DropDownItems.Add(Item(p.IsCustom ? $"{p.Name} (custom)" : p.Name, () => SelectPack(p), p == pack));
        packMenu.DropDownItems.Add(new ToolStripSeparator());
        packMenu.DropDownItems.Add(Item("Open custom sounds folder…", () => OpenSoundsFolder()));
        packMenu.DropDownItems.Add(Item("Reload sound packs", () => _ = ReloadPacksAsync(announce: true)));
        menu.Items.Add(packMenu);

        var volumeMenu = new ToolStripMenuItem("Keyboard volume");
        int current = (int)Math.Round(settings.Volume * 100);
        foreach (int pct in VolumeSteps)
            volumeMenu.DropDownItems.Add(Item($"{pct}%", () => SetVolume(pct / 100f, preview: true), pct == current));
        menu.Items.Add(volumeMenu);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Exit", Quit));
    }

    static ToolStripMenuItem Item(string text, Action onClick, bool isChecked = false, Font? font = null)
    {
        var item = new ToolStripMenuItem(text) { Checked = isChecked };
        if (font != null) item.Font = font;
        item.Click += (_, _) => onClick();
        return item;
    }

    protected override void ExitThreadCore()
    {
        exiting = true;
        showSignal.Set(); // release the listener thread
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        rehookTimer.Stop();
        hook?.Dispose();
        mouseHook?.Dispose();
        if (window != null && !window.IsDisposed) window.CloseForReal();
        tray.Visible = false;
        tray.Dispose();
        audio.Dispose();
        settings.Save();
        iconOn.Dispose();
        iconOff.Dispose();
        windowIcon.Dispose();
        base.ExitThreadCore();
    }
}
