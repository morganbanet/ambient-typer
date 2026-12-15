using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace AmbientTyper;

/// <summary>What the Keyboard and Mouse tabs share: the pack gallery and the row of pack buttons.</summary>
abstract class PackPageBase : Grid
{
    protected readonly AppController App;
    protected readonly MainWindow Window;
    readonly PackKind kind;
    readonly UniformGrid gallery = new() { Columns = 3, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock loadingLabel = Ui.Muted("");
    string gallerySignature = "";

    protected PackPageBase(AppController app, MainWindow window, PackKind kind, string section)
    {
        App = app;
        Window = window;
        this.kind = kind;
        RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto");

        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 8) };
        heading.Children.Add(Ui.Section(section));
        Grid.SetColumn(loadingLabel, 1);
        heading.Children.Add(loadingLabel);
        Children.Add(heading);

        var scroller = new ScrollViewer
        {
            Content = gallery,
            Margin = new Thickness(-5, 0, -5, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Grid.SetRow(scroller, 1);
        Children.Add(scroller);

        // Get more packs / Import / Open folder / Reload, and a tip
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,*"), ColumnSpacing = 10, Margin = new Thickness(0, 14, 0, 16) };
        var more = new PillButton("Get more packs", primary: true);
        more.Click += () => Window.SelectTab(2, kind);
        var import = new PillButton("Import .zip…");
        import.Click += () => _ = Window.ImportWithPickerAsync(kind);
        var folder = new PillButton("Open folder");
        folder.Click += () => App.OpenSoundsFolder(kind);
        var reload = new PillButton("Reload");
        reload.Click += () => _ = App.ReloadPacksAsync();
        var tip = Ui.Text("Tip: drop a pack .zip or a folder of sounds onto this window.", Palette.SmallSize, Palette.Faint, wrap: true);
        tip.TextAlignment = TextAlignment.Right;
        tip.VerticalAlignment = VerticalAlignment.Center;
        tip.Margin = new Thickness(12, 0, 0, 0);
        var all = new Control[] { more, import, folder, reload, tip };
        for (int i = 0; i < all.Length; i++) { Grid.SetColumn(all[i], i); buttons.Children.Add(all[i]); }
        Grid.SetRow(buttons, 2);
        Children.Add(buttons);
    }

    protected IReadOnlyList<SoundPack> Packs => kind == PackKind.Mouse ? App.MousePacks : App.Packs;
    protected SoundPack Current => kind == PackKind.Mouse ? App.CurrentMousePack : App.CurrentPack;

    /// <summary>Adds the two cards at the bottom (settings on the left, live preview on the right).</summary>
    protected void SetBottom(Control left, Control right, double height = 232)
    {
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 18, Height = height };
        bottom.Children.Add(Ui.Card(left));
        var r = Ui.Card(right);
        Grid.SetColumn(r, 1);
        bottom.Children.Add(r);
        Grid.SetRow(bottom, 3);
        Children.Add(bottom);
    }

    public virtual void Refresh()
    {
        loadingLabel.Text = App.IsFetchingDefaults ? "Downloading default packs…" : App.IsLoadingPacks ? "Loading custom packs…" : "";

        string signature = string.Join("|", Packs.Select(p => p.Name + "@" + p.FolderPath)) + "#" + Current.Name + "@" + Current.FolderPath + "#" + Palette.Current.Name;
        if (signature == gallerySignature) return;
        gallerySignature = signature;
        gallery.Children.Clear();
        foreach (var pack in Packs)
        {
            var card = new PackCard(pack, pack == Current) { Margin = new Thickness(5) };
            card.Click += () => { if (kind == PackKind.Mouse) App.SelectMousePack(pack); else App.SelectPack(pack); };
            gallery.Children.Add(card);
        }
    }

    /// <summary>A "Volume ... 50%" label row above a slider.</summary>
    protected static Grid VolumeHeader(string title, TextBlock percent)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(Ui.Bold(title));
        percent.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(percent, 1);
        g.Children.Add(percent);
        return g;
    }

    protected static StackPanel PreviewCard(string title, TextBlock hint, Control preview)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(Ui.Bold(title));
        panel.Children.Add(hint);
        preview.Margin = new Thickness(0, 10, 0, 0);
        preview.Height = 140;
        panel.Children.Add(preview);
        return panel;
    }
}

/// <summary>The Keyboard tab.</summary>
sealed class KeyboardPage : PackPageBase
{
    readonly VolumeSlider volume;
    readonly TextBlock volumePercent = Ui.Muted("");
    readonly Switch release = new(), stereo = new(), startup = new();
    readonly TextBlock previewHint = Ui.Muted("", wrap: true);

    public KeyboardPreview Preview { get; } = new();

    public KeyboardPage(AppController app, MainWindow window) : base(app, window, PackKind.Keyboard, "Keyboard sound pack")
    {
        volume = new VolumeSlider(app.Settings.Volume);
        volume.ValueChanged += (v, final) => app.SetVolume((float)v, preview: final);
        release.Toggled += on => app.SetKeyUpSounds(on);
        stereo.Toggled += on => app.SetStereoSpread(on);
        startup.Toggled += on => { if (app.SetStartAtLogin(on) is { } error) _ = Dialogs.ShowMessageAsync(window, "Start at login", error); };

        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(VolumeHeader("Volume", volumePercent));
        left.Children.Add(volume);
        left.Children.Add(Ui.SwitchRow("Key release sounds", "A softer sound when keys come back up", release));
        left.Children.Add(Ui.SwitchRow("Stereo spread", "Left-hand keys sound from the left", stereo));
        left.Children.Add(Ui.SwitchRow("Start when you log in", "Launch quietly into the background", startup));

        SetBottom(left, PreviewCard("Live preview", previewHint, Preview));
        Refresh();
    }

    public override void Refresh()
    {
        base.Refresh();
        var s = App.Settings;
        volume.Value = s.Volume;
        volumePercent.Text = $"{Math.Round(s.Volume * 100)}%";
        release.IsOn = s.KeyUpSounds;
        stereo.IsOn = s.StereoSpread;
        startup.IsOn = App.StartAtLogin;
        Preview.Pack = App.CurrentPack;
        previewHint.Text = App.CurrentPack.PerKey.Count > 0
            ? "Keys with a dot have their own recorded sound. Others borrow one."
            : "Every key you press anywhere lights up here.";
    }
}

/// <summary>The Mouse tab.</summary>
sealed class MousePage : PackPageBase
{
    readonly VolumeSlider volume;
    readonly TextBlock volumePercent = Ui.Muted("");
    readonly Switch enabled = new(), release = new(), wheel = new(), taps = new();

    public MousePreview Preview { get; } = new();

    public MousePage(AppController app, MainWindow window) : base(app, window, PackKind.Mouse, "Mouse sound pack")
    {
        volume = new VolumeSlider(app.Settings.MouseVolume);
        volume.ValueChanged += (v, final) => app.SetMouseVolume((float)v, preview: final);
        enabled.Toggled += on => app.SetMouseEnabled(on);
        release.Toggled += on => app.SetMouseUpSounds(on);
        wheel.Toggled += on => app.SetMouseWheelSounds(on);
        taps.Toggled += on => app.SetTouchpadTapSounds(on);

        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(Ui.SwitchRow("Mouse click sounds", "Play a sound when you click", enabled));
        left.Children.Add(VolumeHeader("Mouse volume", volumePercent));
        left.Children.Add(volume);
        left.Children.Add(Ui.SwitchRow("Button release sounds", "A softer click when buttons come back up", release));
        left.Children.Add(Ui.SwitchRow("Scroll wheel sounds", "A tiny tick for each notch you scroll", wheel));
        left.Children.Add(Ui.SwitchRow("Touchpad tap sounds", "A click when you tap the touchpad to click", taps));

        SetBottom(left, PreviewCard("Live preview", Ui.Muted("Click and scroll anywhere. Dots mark buttons with their own sound.", wrap: true), Preview), height: 272);
        Refresh();
    }

    public override void Refresh()
    {
        base.Refresh();
        var s = App.Settings;
        enabled.IsOn = s.MouseEnabled;
        volume.Value = s.MouseVolume;
        volumePercent.Text = $"{Math.Round(s.MouseVolume * 100)}%";
        release.IsOn = s.MouseUpSounds;
        wheel.IsOn = s.MouseWheelSounds;
        taps.IsOn = s.TouchpadTapSounds;
        Preview.Pack = App.CurrentMousePack;
    }
}
