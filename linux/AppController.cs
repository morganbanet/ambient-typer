using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AmbientTyper;

/// <summary>
/// The app's controller (the Linux counterpart of the Windows TrayApp): owns the settings, audio engine, input
/// monitor, sound packs, tray icon and window. The window and the tray menu read state from here and change it
/// through the public methods. Everything here runs on the UI thread except the input callbacks.
/// </summary>
sealed class AppController
{
    public static readonly int[] VolumeSteps = { 10, 25, 40, 50, 65, 80, 100 };
    const long MinMsBetweenPresses = 5;     // guards against floods of injected key events
    const long MinMsBetweenWheelTicks = 30; // smooth-scrolling wheels fire very fast
    const float MousePan = 0.35f;
    const int TapReleaseMs = 70;           // a tap's "release" follows its "press" this much later, like a quick click           // with stereo spread on, the mouse sits to the right of the keyboard

    readonly Settings settings = Settings.Load();
    readonly AudioEngine audio = new();
    readonly InputMonitor input = new();
    readonly IClassicDesktopStyleApplicationLifetime lifetime;
    readonly SingleInstance instance;
    readonly object playGate = new();
    readonly Random rng = new();
    readonly TrayManager tray;
    MainWindow? window;
    volatile bool windowOpen;
    bool exiting;

    List<SoundPack> packs;
    List<SoundPack> mousePacks;
    volatile SoundPack pack;
    volatile SoundPack mousePack;
    long lastPressAt, lastWheelAt;

    /// <summary>Raised (on the UI thread) whenever anything the UI shows has changed.</summary>
    public event Action? StateChanged;
    /// <summary>Raised (on the UI thread, while the window is open) for every key press (true) and release (false).</summary>
    public event Action<KeyInfo, bool>? KeyActivity;
    /// <summary>Raised (on the UI thread, while the window is open) for every mouse button press/release and wheel tick.</summary>
    public event Action<string, bool>? MouseActivity;

    public Settings Settings => settings;
    public IReadOnlyList<SoundPack> Packs => packs;
    public IReadOnlyList<SoundPack> MousePacks => mousePacks;
    public SoundPack CurrentPack => pack;
    public SoundPack CurrentMousePack => mousePack;
    public bool StartAtLogin => Autostart.IsEnabled;
    public bool IsLoadingPacks { get; private set; }
    /// <summary>True while the default packs are being downloaded on first run.</summary>
    public bool IsFetchingDefaults { get; private set; }
    public SoundPack? LastInstalled { get; private set; }
    public InputStatus InputStatus => input.Status;
    public string? AudioProblem => audio.Problem;

    public AppController(IClassicDesktopStyleApplicationLifetime lifetime, SingleInstance instance, bool showWindow)
    {
        this.lifetime = lifetime;
        this.instance = instance;
        audio.Volume = 1f; // keyboard and mouse volumes are applied per sound

        // "Start when you log in" is on by default: switch it on the first time the app runs.
        if (!settings.LoginStartDefaultApplied)
        {
            try { Autostart.Set(true); } catch { }
            settings.LoginStartDefaultApplied = true;
            settings.Save();
        }
        Palette.Apply(settings.ThemeName);

        // Built-in packs are ready instantly; custom packs (which may need decoding) load in the background.
        packs = BuiltInPacks.All.ToList();
        mousePacks = BuiltInPacks.Mouse.ToList();
        pack = FindSavedPack();
        mousePack = FindSavedMousePack();

        tray = new TrayManager(this);

        input.KeyDown += OnKeyDown;
        input.KeyUp += OnKeyUp;
        input.Button += OnMouseButton;
        input.Tap += OnTouchpadTap;
        TouchpadSettings.Refresh();
        input.StatusChanged += _ => Dispatcher.UIThread.Post(Changed);

        // Launching the app again while we're running brings the window up.
        instance.Listen(message =>
        {
            if (message == "show") Dispatcher.UIThread.Post(ShowWindow);
        });

        _ = LoadPacksAsync();

        if (!settings.Welcomed)
        {
            settings.Welcomed = true;
            settings.Save();
            showWindow = true;
        }
        if (showWindow) ShowWindow();
    }

    // ---------- keyboard and mouse → sound (called on the input thread) ----------

    void OnKeyDown(KeyInfo key)
    {
        if (windowOpen) Dispatcher.UIThread.Post(() => KeyActivity?.Invoke(key, true));
        if (!settings.Enabled) return;
        long now = Environment.TickCount64;
        if (now - lastPressAt < MinMsBetweenPresses) return;
        lastPressAt = now;

        lock (playGate)
        {
            var p = pack;
            var clip = p.PickDown(key, rng);
            if (clip != null) PlayAt(clip, p.Gain * settings.Volume, settings.StereoSpread ? KeyLayout.Pan(key.Vk) : 0f, p.RandomVariation);
        }
    }

    void OnKeyUp(KeyInfo key)
    {
        if (windowOpen) Dispatcher.UIThread.Post(() => KeyActivity?.Invoke(key, false));
        if (!settings.Enabled || !settings.KeyUpSounds) return;
        lock (playGate)
        {
            var p = pack;
            var clip = p.PickUp(key, rng);
            if (clip != null) PlayAt(clip, p.Gain * settings.Volume, settings.StereoSpread ? KeyLayout.Pan(key.Vk) : 0f, p.RandomVariation);
        }
    }

    void OnMouseButton(string code, bool down)
    {
        if (windowOpen) Dispatcher.UIThread.Post(() => MouseActivity?.Invoke(code, down));
        if (!settings.Enabled || !settings.MouseEnabled) return;

        if (code.StartsWith("MouseWheel", StringComparison.Ordinal))
        {
            if (!settings.MouseWheelSounds) return;
            long now = Environment.TickCount64;
            if (now - lastWheelAt < MinMsBetweenWheelTicks) return;
            lastWheelAt = now;
        }
        else if (!down && !settings.MouseUpSounds) return;

        lock (playGate)
        {
            var p = mousePack;
            var clip = p.PickMouse(code, down, rng);
            if (clip != null) PlayAt(clip, p.Gain * settings.MouseVolume, settings.StereoSpread ? MousePan : 0f, p.RandomVariation);
        }
    }

    /// <summary>A touchpad tap: sounds like a click of that button (press, then release a moment later).</summary>
    void OnTouchpadTap(string code)
    {
        if (!settings.TouchpadTapSounds || !TouchpadSettings.TapToClick) return;
        OnMouseButton(code, true);
        _ = Task.Delay(TapReleaseMs).ContinueWith(_ => OnMouseButton(code, false), TaskScheduler.Default);
    }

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
        lock (playGate)
        {
            var clip = pack.PickDown(KeyKind.Key, rng);
            if (clip != null) audio.Play(clip, pack.Gain * settings.Volume, 1f, 0f);
        }
    }

    public void PreviewMouse()
    {
        lock (playGate)
        {
            var clip = mousePack.PickMouse("MouseLeft", true, rng);
            if (clip != null) audio.Play(clip, mousePack.Gain * settings.MouseVolume, 1f, 0f);
        }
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

    /// <summary>Turns starting at login on or off. Returns an error message, or null.</summary>
    public string? SetStartAtLogin(bool on)
    {
        string? error = null;
        try { Autostart.Set(on); }
        catch (Exception ex) { error = "Couldn't change the startup setting: " + ex.Message; }
        Changed();
        return error;
    }

    public void SetTheme(string name)
    {
        if (name == Palette.Current.Name) return;
        settings.ThemeName = name;
        settings.Save();
        Palette.Apply(name);
        tray.Update();
        window?.ApplyTheme();
    }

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

    public void SetTouchpadTapSounds(bool on) { settings.TouchpadTapSounds = on; settings.Save(); Changed(); }

    // ----- keyboard access -----

    /// <summary>
    /// Asks for permission to read the keyboard (adds the user to the "input" group and opens up the devices
    /// plugged in now) and starts listening. When the user is already in the group but this copy started before
    /// that, a restart under the group (with sg, where it's installed) avoids asking again. Returns an error or
    /// follow-up message, or null when it worked (or the app is restarting).
    /// </summary>
    public async Task<string?> GrantInputAccessAsync()
    {
        if (!(InputAccess.IsListedInGroup() && InputAccess.CanRelaunchWithGroup))
        {
            string? error = await InputAccess.GrantAsync();
            if (error != null) return error;
            input.Retry();
            if (await WaitForKeyboardAsync()) return null;
        }

        if (InputAccess.CanRelaunchWithGroup)
        {
            instance.Dispose(); // the new copy becomes the one that's running
            if (InputAccess.RelaunchWithGroup())
            {
                Quit();
                return null;
            }
        }
        return "Done. Log out and back in to finish.";
    }

    /// <summary>Waits up to two seconds for the input thread to open a keyboard after a <see cref="InputMonitor.Retry"/>.</summary>
    async Task<bool> WaitForKeyboardAsync()
    {
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(100);
            if (input.Status is { Scanned: true, Keyboards: > 0 }) return true;
        }
        return false;
    }

    // ----- packs -----

    SoundPack FindSavedPack() => packs.FirstOrDefault(p => p.Name == settings.Pack) ?? packs[0];
    SoundPack FindSavedMousePack() => mousePacks.FirstOrDefault(p => p.Name == settings.MousePack) ?? mousePacks[0];

    /// <summary>The installed pack that came from the given library pack, if any.</summary>
    public SoundPack? FindInstalled(string libraryId) =>
        packs.Concat(mousePacks).FirstOrDefault(p => p.Library?.Id == libraryId);

    public bool IsCurrent(SoundPack p) => p == pack || p == mousePack;

    async Task LoadPacksAsync()
    {
        await ReloadPacksAsync();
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
            await ReloadPacksAsync(); // picks the saved (default) packs up by name
        }
    }

    /// <summary>Re-scans the sounds folder. Returns the problems found with individual packs.</summary>
    public async Task<List<string>> ReloadPacksAsync()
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
        var errors = await ReloadPacksAsync();
        bool Match(SoundPack p) => string.Equals(p.FolderPath, folder, StringComparison.Ordinal);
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
            Desktop.Open(CustomPacks.FolderFor(kind));
        }
        catch { }
    }

    public void OpenUrl(string url)
    {
        if (!url.StartsWith(LibraryClient.Base + "/", StringComparison.Ordinal) && url != LibraryClient.Base) return; // only our own library pages
        Desktop.Open(url);
    }

    // ---------- window ----------

    public void ShowWindow()
    {
        if (exiting) return;
        if (window == null)
        {
            window = new MainWindow(this);
            window.HiddenToTray += OnWindowHiddenToTray;
        }
        windowOpen = true;
        window.ShowAndActivate();
    }

    public void WindowHidden() => windowOpen = false;

    void OnWindowHiddenToTray()
    {
        windowOpen = false;
        if (settings.TrayHintShown) return;
        settings.TrayHintShown = true;
        settings.Save();
        Desktop.Notify("Still running",
            "Ambient Typer keeps playing sounds in the background. Open it again from its icon in the top bar, or from your apps.");
    }

    public void Quit()
    {
        if (exiting) return;
        exiting = true;
        windowOpen = false;
        input.Dispose();
        window?.CloseForReal();
        tray.Dispose();
        audio.Dispose();
        settings.Save();
        instance.Dispose();
        lifetime.Shutdown();
    }

    void Changed()
    {
        tray.Update();
        StateChanged?.Invoke();
    }
}
