using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace AmbientTyper;

/// <summary>
/// The settings window: header with the master switch, a banner when something needs attention (keyboard access,
/// sound output), and four tabs. Closing it hides it; the app keeps running in the tray.
/// </summary>
sealed class MainWindow : Window
{
    const double DesignWidth = 862, DesignHeight = 722;
    static readonly string[] TabNames = { "Keyboard", "Mouse", "Get more packs", "Settings" };

    readonly AppController app;
    readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool reallyClosing;
    int tab;

    Switch powerSwitch = null!;
    Border banner = null!;
    StackPanel tabStrip = null!;
    ContentControl pageHost = null!;
    KeyboardPage keyboardPage = null!;
    MousePage mousePage = null!;
    LibraryBrowser libraryBrowser = null!;
    SettingsPage settingsPage = null!;
    string bannerKey = "";
    string? bannerMessage;
    bool granting;

    /// <summary>Raised when the user closes the window (it's hidden, the app keeps running).</summary>
    public event Action? HiddenToTray;

    public MainWindow(AppController app)
    {
        this.app = app;
        Title = "Ambient Typer";
        MinWidth = 780;
        MinHeight = 660;
        Width = app.Settings.WindowWidth >= MinWidth ? app.Settings.WindowWidth : DesignWidth;
        Height = app.Settings.WindowHeight >= MinHeight ? app.Settings.WindowHeight : DesignHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Build();

        app.StateChanged += Refresh;
        app.KeyActivity += (key, down) =>
        {
            if (KeyCodes.FromKey(key) is { } code) { if (down) keyboardPage.Preview.Press(code); else keyboardPage.Preview.Release(code); }
        };
        app.MouseActivity += (code, down) => mousePage.Preview.Activity(code, down);
        statusTimer.Tick += (_, _) => RefreshBanner();

        Closing += (_, e) =>
        {
            app.SaveWindowSize((int)Width, (int)Height);
            if (reallyClosing) return;
            e.Cancel = true;
            Hide();
            statusTimer.Stop();
            HiddenToTray?.Invoke();
        };

#pragma warning disable CS0618 // IDataObject still works in Avalonia 11; the newer DataTransfer API is 11.3+ only
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, OnDrop);
#pragma warning restore CS0618
    }

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        statusTimer.Start();
        RefreshBanner();
        if (tab == 2) libraryBrowser.Activate();
    }

    public void CloseForReal()
    {
        reallyClosing = true;
        statusTimer.Stop();
        Close();
    }

    /// <summary>Rebuilds everything in the new theme's colours, on the same tab.</summary>
    public void ApplyTheme()
    {
        Build();
        if (IsVisible && tab == 2) libraryBrowser.Activate();
    }

    void Build()
    {
        if (Application.Current is { } application)
            application.RequestedThemeVariant = Palette.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        Background = Palette.B(Palette.Bg);
        FontFamily = Palette.Body;
        Icon = LoadIcon(Palette.Current, 256);

        keyboardPage = new KeyboardPage(app, this);
        mousePage = new MousePage(app, this);
        libraryBrowser = new LibraryBrowser(app);
        settingsPage = new SettingsPage(app, this);

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            Margin = new Thickness(34, 26, 30, 22),
        };

        // header: title and subtitle, and the master switch
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titles = new StackPanel { Spacing = 6 };
        titles.Children.Add(new TextBlock
        {
            Text = "Ambient Typer", FontFamily = Palette.Title, FontSize = Palette.TitleSize, FontWeight = FontWeight.Bold,
            Foreground = Palette.B(Palette.Text),
        });
        titles.Children.Add(Ui.Text("Satisfying keyboard and mouse sounds, everywhere you type and click.", Palette.BodySize, Palette.Muted));
        header.Children.Add(titles);
        powerSwitch = new Switch(app.Settings.Enabled);
        powerSwitch.Toggled += on => app.SetEnabled(on);
        var power = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0) };
        power.Children.Add(new TextBlock { Text = "Sounds on", FontFamily = Palette.Body, FontSize = Palette.BodySize, FontWeight = FontWeight.Bold, Foreground = Palette.B(Palette.Text), VerticalAlignment = VerticalAlignment.Center });
        power.Children.Add(powerSwitch);
        Grid.SetColumn(power, 1);
        header.Children.Add(power);
        root.Children.Add(header);

        banner = new Border { IsVisible = false, Margin = new Thickness(0, 16, 0, 0) };
        Grid.SetRow(banner, 1);
        root.Children.Add(banner);

        // tabs
        var tabs = new Border
        {
            BorderBrush = Palette.B(Palette.Border),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 18, 0, 14),
        };
        tabStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        tabs.Child = tabStrip;
        Grid.SetRow(tabs, 2);
        root.Children.Add(tabs);

        pageHost = new ContentControl();
        Grid.SetRow(pageHost, 3);
        root.Children.Add(pageHost);

        Content = root;
        bannerKey = "";
        BuildTabs();
        SelectTab(tab);
        Refresh();
    }

    void BuildTabs()
    {
        tabStrip.Children.Clear();
        for (int i = 0; i < TabNames.Length; i++)
        {
            int index = i;
            bool on = i == tab;
            var label = new TextBlock
            {
                Text = TabNames[i], FontFamily = Palette.Body, FontSize = Palette.TabSize, FontWeight = FontWeight.Bold,
                Foreground = Palette.B(on ? Palette.Text : Palette.Muted), HorizontalAlignment = HorizontalAlignment.Center,
            };
            var underline = new Border
            {
                Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 8, 0, -1),
                Background = on ? Palette.B(Palette.Accent) : Brushes.Transparent,
            };
            var item = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 8, 0, 8, 0), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
            item.Children.Add(label);
            item.Children.Add(underline);
            item.PointerEntered += (_, _) => { if (index != tab) label.Foreground = Palette.B(Palette.Text); };
            item.PointerExited += (_, _) => { if (index != tab) label.Foreground = Palette.B(Palette.Muted); };
            item.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) SelectTab(index); };
            tabStrip.Children.Add(item);
        }
    }

    public void SelectTab(int index, PackKind? libraryKind = null)
    {
        tab = index;
        BuildTabs();
        pageHost.Content = index switch
        {
            1 => mousePage,
            2 => libraryBrowser,
            3 => settingsPage,
            _ => keyboardPage,
        };
        if (index == 2) libraryBrowser.Activate(libraryKind);
    }

    void Refresh()
    {
        powerSwitch.IsOn = app.Settings.Enabled;
        keyboardPage.Refresh();
        mousePage.Refresh();
        libraryBrowser.RefreshRowStates();
        settingsPage.Refresh();
        RefreshBanner();
    }

    // ---------------------------------------------------------------- the attention banner

    void RefreshBanner()
    {
        var status = app.InputStatus;
        string key;
        string title, body;
        var buttons = new List<PillButton>();

        if (status.NeedsPermission)
        {
            if (InputAccess.IsListedInGroup() && InputAccess.CanRelaunchWithGroup)
            {
                key = "restart";
                title = "Almost there: restart Ambient Typer to hear your keyboard";
                body = "You've been given access. Click Restart, or log out and back in.";
                var restart = new PillButton(granting ? "Restarting…" : "Restart", primary: true) { Enabled = !granting };
                restart.Click += () => _ = GrantAsync();
                buttons.Add(restart);
            }
            else if (InputAccess.IsListedInGroup())
            {
                // In the group, but this copy started before that, and there's no sg to restart under it.
                key = "finish";
                title = "Almost there: one more step to hear your keyboard";
                body = "You've been given access, but it only reaches apps started after you next log in. Click Finish (you'll be asked for your password again), or log out and back in.";
                var finish = new PillButton(granting ? "Waiting…" : "Finish…", primary: true) { Enabled = !granting };
                finish.Click += () => _ = GrantAsync();
                buttons.Add(finish);
            }
            else
            {
                key = "permission";
                title = "Ambient Typer can't hear your keyboard yet";
                body = "Ubuntu only lets members of the \"input\" group read keyboards and mice. Allow it once (you'll be asked for your password) and sounds start straight away.";
                var allow = new PillButton(granting ? "Waiting…" : "Allow access…", primary: true) { Enabled = !granting };
                allow.Click += () => _ = GrantAsync();
                buttons.Add(allow);
            }
        }
        else if (status.Scanned && status.Keyboards == 0)
        {
            key = "nokeyboard";
            title = "No keyboard found";
            body = "Ambient Typer is waiting for a keyboard to be connected.";
        }
        else if (app.AudioProblem is { } problem)
        {
            key = "audio:" + problem;
            title = "No sound output";
            body = problem + ". Ambient Typer keeps trying in the background.";
        }
        else
        {
            key = "";
            title = body = "";
        }

        key += "|" + bannerMessage + "|" + granting;
        if (key == bannerKey) return;
        bannerKey = key;

        if (title.Length == 0) { banner.IsVisible = false; return; }
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Bold(title, Palette.BodySize));
        text.Children.Add(Ui.Muted(body, wrap: true));
        if (bannerMessage != null) text.Children.Add(Ui.Text(bannerMessage, Palette.SmallSize, Palette.Warning, wrap: true));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        grid.Children.Add(text);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in buttons) actions.Children.Add(b);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        banner.Background = Palette.B(Palette.Mix(Palette.Surface, Palette.Warning, 0.10));
        banner.BorderBrush = Palette.B(Palette.Mix(Palette.Border, Palette.Warning, 0.45));
        banner.BorderThickness = new Thickness(1);
        banner.CornerRadius = new CornerRadius(12);
        banner.Padding = new Thickness(18, 12);
        banner.Child = grid;
        banner.IsVisible = true;
    }

    async Task GrantAsync()
    {
        if (granting) return;
        granting = true;
        bannerMessage = null;
        RefreshBanner();
        string? message = await app.GrantInputAccessAsync(); // null: listening now, or the app is restarting
        granting = false;
        bannerMessage = message is null or "Cancelled." ? null : message;
        RefreshBanner();
    }

    // ---------------------------------------------------------------- importing packs

    /// <summary>The kind of pack the current tab is about (mouse on the Mouse tab, else keyboard).</summary>
    PackKind CurrentKind => tab == 1 ? PackKind.Mouse : PackKind.Keyboard;

    public async Task ImportWithPickerAsync(PackKind kind)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = kind == PackKind.Mouse ? "Import a mouse sound pack" : "Import a keyboard sound pack",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Sound pack (.zip)") { Patterns = new[] { "*.zip" } } },
        });
        string? path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null) await ImportAsync(path, kind);
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
#pragma warning disable CS0618
        var paths = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToList() ?? new List<string>();
        foreach (string path in paths)
            if (Directory.Exists(path) || path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                await ImportAsync(path, CurrentKind);
#pragma warning restore CS0618
    }

    async Task ImportAsync(string path, PackKind kind)
    {
        string? error = await app.ImportPackAsync(path, kind);
        if (error != null) await Dialogs.ShowMessageAsync(this, "Couldn't import the pack", error);
        else if (app.LastInstalled is { } installed && installed.Kind != kind)
            SelectTab(installed.Kind == PackKind.Mouse ? 1 : 0); // a mouse pack dropped on the keyboard tab, say
    }

    public static WindowIcon LoadIcon(ThemePalette theme, int size) =>
        new(AssetLoader.Open(new Uri($"avares://ambient-typer/Assets/icons/{theme.Name.ToLowerInvariant()}-{size}.png")));
}
