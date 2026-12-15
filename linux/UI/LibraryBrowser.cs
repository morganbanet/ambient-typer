using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AmbientTyper;

/// <summary>One pack in the library list: icon, name, author/license/size, and an Install/Use/Update button.</summary>
sealed class LibraryRow : Border
{
    readonly Border iconBox;
    readonly PillButton action = new("Install", primary: true, width: 112);

    public LibraryPack Pack { get; }
    public event Action<LibraryRow>? ActionClicked;
    public event Action<LibraryRow>? NameClicked;

    public LibraryRow(LibraryPack pack)
    {
        Pack = pack;
        Background = Palette.B(Palette.Surface);
        BorderBrush = Palette.B(Palette.Border);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(14, 10);
        Margin = new Thickness(0, 0, 0, 8);
        MinHeight = 76;

        // icon, or a lettered placeholder until it loads
        string letter = pack.Name.Trim() is { Length: > 0 } n ? n[..1].ToUpperInvariant() : "?";
        iconBox = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Background = Palette.B(Palette.Mix(Palette.Surface, Palette.Accent, pack.Kind == PackKind.Mouse ? 0.18 : 0.28)),
            Child = new TextBlock
            {
                Text = letter, FontFamily = Palette.Body, FontSize = Palette.CardTitleSize, FontWeight = FontWeight.Bold,
                Foreground = Palette.B(Palette.Accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
            VerticalAlignment = VerticalAlignment.Center,
        };

        var name = Ui.Bold(pack.Name, Palette.CardTitleSize);
        name.Cursor = new Cursor(StandardCursorType.Hand);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(name, "Open this pack's page on mechvibes.com");
        name.PointerEntered += (_, _) => name.TextDecorations = TextDecorations.Underline;
        name.PointerExited += (_, _) => name.TextDecorations = null;
        name.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) NameClicked?.Invoke(this); };

        var meta = new List<string>();
        if (pack.BuiltIn) meta.Add("Official");
        if (!string.IsNullOrWhiteSpace(pack.Author)) meta.Add("by " + pack.Author);
        if (!string.IsNullOrWhiteSpace(pack.License)) meta.Add(pack.License!);
        meta.Add(FormatSize(pack.ZipSize));
        meta.Add($"{pack.Downloads:N0} download{(pack.Downloads == 1 ? "" : "s")}");
        string desc = (pack.Description ?? "").ReplaceLineEndings(" ").Trim();
        if (desc.Length == 0 && pack.SoundProfiles is { Length: > 0 } profiles) desc = string.Join(", ", profiles);

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(Ui.Muted(string.Join("  ·  ", meta)));
        if (desc.Length > 0) text.Children.Add(Ui.Text(desc, Palette.SmallSize, Palette.Faint));

        action.VerticalAlignment = VerticalAlignment.Center;
        action.Click += () => ActionClicked?.Invoke(this);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14 };
        grid.Children.Add(iconBox);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(action, 2);
        grid.Children.Add(action);
        Child = grid;
    }

    static string FormatSize(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1048576.0:0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    public void SetIcon(Bitmap bitmap) => iconBox.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };

    /// <summary>Sets the button text and style. Disabled buttons look muted and ignore clicks.</summary>
    public void SetAction(string text, bool primary, bool enabled)
    {
        action.Text = text;
        action.Primary = primary;
        action.Enabled = enabled;
    }
}

/// <summary>The "Get more packs" tab: search and install packs from the Mechvibes community library.</summary>
sealed class LibraryBrowser : Grid
{
    readonly AppController app;
    readonly TextBox search;
    readonly Segmented kindPicker = new(0, "Keyboard", "Mouse");
    readonly Segmented sortPicker = new(1, "Newest", "Popular");
    readonly Switch officialSwitch = new(on: true); // official Mechvibes packs first; switch off for everything
    readonly StackPanel list = new();
    readonly ScrollViewer scroller;
    readonly PillButton more = new("Load more", width: 160) { HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
    readonly TextBlock status = Ui.Muted("");
    readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(450) };
    readonly List<LibraryRow> rows = new();
    CancellationTokenSource? loadCts, installCts;
    LibraryRow? installing;
    string? nextCursor;
    bool loaded;

    public LibraryBrowser(AppController app)
    {
        this.app = app;
        RowDefinitions = new RowDefinitions("Auto,*,Auto");

        // search box with a magnifier
        search = new TextBox
        {
            Watermark = "Search packs…",
            FontFamily = Palette.Body,
            FontSize = Palette.BodySize,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Palette.B(Palette.Text),
            CaretBrush = Palette.B(Palette.Text),
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0),
            MinHeight = 0,
        };
        foreach (string key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" })
            search.Resources[key] = Brushes.Transparent;
        foreach (string key in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" })
            search.Resources[key] = Brushes.Transparent;
        foreach (string key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" })
            search.Resources[key] = Palette.B(Palette.Text);
        foreach (string key in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" })
            search.Resources[key] = Palette.B(Palette.Faint);
        search.Resources["TextControlSelectionHighlightColor"] = Palette.B(Palette.WithAlpha(Palette.Accent, 0.35));
        search.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter) { debounce.Stop(); Reload(); } };
        debounce.Tick += (_, _) => { debounce.Stop(); Reload(); };

        var searchBox = new Border
        {
            Background = Palette.B(Palette.Surface), BorderBrush = Palette.B(Palette.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Height = 36, Padding = new Thickness(10, 0),
        };
        var searchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        searchRow.Children.Add(new MagnifierIcon { VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(search, 1);
        searchRow.Children.Add(search);
        searchBox.Child = searchRow;

        kindPicker.SelectionChanged += _ => Reload();
        sortPicker.SelectionChanged += _ => Reload();
        officialSwitch.Toggled += _ => Reload();

        var official = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        official.Children.Add(new TextBlock { Text = "Official only", FontFamily = Palette.Body, FontSize = Palette.BodySize, Foreground = Palette.B(Palette.Muted), VerticalAlignment = VerticalAlignment.Center });
        official.Children.Add(officialSwitch);

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 12) };
        var topItems = new Control[] { searchBox, kindPicker, sortPicker, official };
        for (int i = 0; i < topItems.Length; i++) { Grid.SetColumn(topItems[i], i); top.Children.Add(topItems[i]); }
        Children.Add(top);

        more.Margin = new Thickness(0, 4, 0, 8);
        more.Click += () => _ = LoadAsync(append: rows.Count > 0 && nextCursor != null);
        var listWithMore = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        listWithMore.Children.Add(list);
        listWithMore.Children.Add(more);
        scroller = new ScrollViewer { Content = listWithMore, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroller, 1);
        Children.Add(scroller);

        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, Margin = new Thickness(0, 10, 0, 0) };
        bottom.Children.Add(status);
        var credit = Ui.Text("Packs by the Mechvibes community · mechvibes.com", Palette.SmallSize, Palette.Muted);
        credit.Cursor = new Cursor(StandardCursorType.Hand);
        credit.PointerEntered += (_, _) => credit.TextDecorations = TextDecorations.Underline;
        credit.PointerExited += (_, _) => credit.TextDecorations = null;
        credit.PointerReleased += (_, _) => app.OpenUrl(LibraryClient.Base + "/sound-packs");
        Grid.SetColumn(credit, 1);
        bottom.Children.Add(credit);
        Grid.SetRow(bottom, 2);
        Children.Add(bottom);
    }

    /// <summary>Called when the tab is shown. Loads the first page the first time.</summary>
    public void Activate(PackKind? kind = null)
    {
        if (kind is { } k && kindPicker.SelectedIndex != (int)k)
        {
            kindPicker.SelectedIndex = (int)k;
            Reload();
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
            list.Children.Clear();
            rows.Clear();
            nextCursor = null;
            scroller.Offset = default;
        }
        more.IsVisible = false;
        SetStatus("Loading packs from mechvibes.com…", Palette.Muted);
        try
        {
            var kind = kindPicker.SelectedIndex == 1 ? PackKind.Mouse : PackKind.Keyboard;
            var page = await LibraryClient.ListAsync(search.Text, kind, sortPicker.SelectedIndex == 1,
                officialSwitch.IsOn, append ? nextCursor : null, cts.Token);
            if (cts.IsCancellationRequested) return;
            foreach (var pack in page.Packs.Where(p => p.Kind == kind))
            {
                var row = new LibraryRow(pack);
                row.ActionClicked += OnRowAction;
                row.NameClicked += r => app.OpenUrl(r.Pack.PageUrl);
                rows.Add(row);
                list.Children.Add(row);
                _ = LoadIconAsync(row, cts.Token);
            }
            nextCursor = page.NextCursor;
            RefreshRowStates();
            more.Text = "Load more";
            more.IsVisible = nextCursor != null;
            SetStatus(rows.Count == 0 ? "No packs match your search." : $"Showing {rows.Count} pack{(rows.Count == 1 ? "" : "s")}.", Palette.Muted);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            more.Text = "Try again";
            more.IsVisible = true;
            SetStatus("Couldn't reach mechvibes.com. Check your connection and try again. (" + ex.Message + ")", Palette.Warning);
        }
    }

    static async Task LoadIconAsync(LibraryRow row, CancellationToken ct)
    {
        byte[]? bytes = await LibraryClient.FetchIconBytesAsync(row.Pack.IconUrl, ct);
        if (bytes == null || ct.IsCancellationRequested) return;
        try
        {
            using var ms = new MemoryStream(bytes);
            row.SetIcon(Bitmap.DecodeToWidth(ms, 96, BitmapInterpolationMode.HighQuality));
        }
        catch
        {
            // unsupported format: keep the lettered placeholder
        }
    }

    void SetStatus(string text, Color color)
    {
        status.Text = text;
        status.Foreground = Palette.B(color);
    }

    /// <summary>Updates every row's button to match what's installed and in use.</summary>
    public void RefreshRowStates()
    {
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
        SetStatus($"Installing \"{row.Pack.Name}\"…", Palette.Muted);
        var progress = new Progress<double>(p => row.SetAction($"Downloading {p:P0}", false, false));
        string? error = await app.InstallFromLibraryAsync(row.Pack, progress, installCts.Token);
        installing = null;
        installCts = null;
        RefreshRowStates();
        if (error != null)
        {
            SetStatus(error, Palette.Warning);
            if (TopLevel.GetTopLevel(this) is Window owner) await Dialogs.ShowMessageAsync(owner, "Ambient Typer", error);
        }
        else
        {
            string where = row.Pack.Kind == PackKind.Mouse ? "Mouse" : "Keyboard";
            SetStatus($"Installed \"{row.Pack.Name}\" and switched to it. Find it on the {where} tab.", Palette.Accent);
        }
    }
}

/// <summary>The magnifying-glass icon in the search box.</summary>
sealed class MagnifierIcon : Control
{
    public MagnifierIcon() { Width = 22; Height = 22; }

    public override void Render(DrawingContext g)
    {
        var pen = new Pen(Palette.B(Palette.Muted), 1.8, lineCap: PenLineCap.Round);
        g.DrawEllipse(null, pen, new Point(9, 10), 5.5, 5.5);
        g.DrawLine(pen, new Point(13, 14), new Point(17.5, 18.5));
    }
}
