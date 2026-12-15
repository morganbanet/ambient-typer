using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AmbientTyper;

/// <summary>
/// The Settings tab: the theme picker, keyboard access (the Linux stand-in for Windows' Quiet apps, which needs to
/// know the focused app and isn't possible under Wayland), and app-level things like starting at login and quitting.
/// </summary>
sealed class SettingsPage : ScrollViewer
{
    readonly AppController app;
    readonly MainWindow window;
    readonly TextBlock accessTitle = Ui.Bold("");
    readonly TextBlock accessBody = Ui.Muted("", wrap: true);
    readonly Switch startup = new();

    public SettingsPage(AppController app, MainWindow window)
    {
        this.app = app;
        this.window = window;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        var page = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 4, 0) };

        // Appearance
        page.Children.Add(Ui.Section("Appearance"));
        var themes = new UniformGrid { Columns = 3, Margin = new Thickness(-5, 0, -5, 10) };
        foreach (var theme in Palette.All) themes.Children.Add(ThemeCard(theme));
        page.Children.Add(themes);

        // Keyboard access
        page.Children.Add(Ui.Section("Keyboard and mouse access"));
        var access = new StackPanel { Spacing = 6 };
        access.Children.Add(accessTitle);
        access.Children.Add(accessBody);
        access.Children.Add(Ui.Text(
            "Ambient Typer reads key presses straight from Linux's input devices, so it works on Wayland and X11 alike. "
            + "It only notices that a key or button went down; nothing is stored or sent anywhere.",
            Palette.SmallSize, Palette.Faint, wrap: true));
        var accessCard = Ui.Card(access);
        accessCard.Margin = new Thickness(0, 0, 0, 10);
        page.Children.Add(accessCard);

        // App
        page.Children.Add(Ui.Section("App"));
        startup.Toggled += on => { if (app.SetStartAtLogin(on) is { } error) _ = Dialogs.ShowMessageAsync(window, "Start at login", error); };
        var appPanel = new StackPanel { Spacing = 14 };
        appPanel.Children.Add(Ui.SwitchRow("Start when you log in", "Launch quietly into the background", startup));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var folder = new PillButton("Open sounds folder");
        folder.Click += () => app.OpenSoundsFolder();
        var quit = new PillButton("Quit Ambient Typer");
        quit.Click += app.Quit;
        buttons.Children.Add(folder);
        buttons.Children.Add(quit);
        var version = typeof(SettingsPage).Assembly.GetName().Version;
        var info = Ui.Text($"Version {version?.ToString(3)}  ·  Closing the window keeps sounds playing; quit here or from the tray icon.",
            Palette.SmallSize, Palette.Faint, wrap: true);
        info.VerticalAlignment = VerticalAlignment.Center;
        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        bottomRow.Children.Add(buttons);
        Grid.SetColumn(info, 1);
        bottomRow.Children.Add(info);
        appPanel.Children.Add(bottomRow);
        page.Children.Add(Ui.Card(appPanel));

        Content = page;
        Refresh();
    }

    Control ThemeCard(ThemePalette theme)
    {
        bool current = theme.Name == Palette.Current.Name;
        var nameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 10, 0, 2) };
        nameRow.Children.Add(Ui.Bold(theme.Name, Palette.CardTitleSize));
        if (current)
        {
            var inUse = Ui.Text("IN USE", Palette.SectionSize, Palette.Accent, FontWeight.Bold);
            inUse.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(inUse, 1);
            nameRow.Children.Add(inUse);
        }
        var panel = new StackPanel();
        panel.Children.Add(new ThemeThumbnail(theme));
        panel.Children.Add(nameRow);
        panel.Children.Add(Ui.Muted(theme.Blurb));

        var card = new Border
        {
            Margin = new Thickness(5),
            Padding = new Thickness(current ? 11 : 12),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(current ? 2 : 1),
            BorderBrush = Palette.B(current ? Palette.Accent : Palette.Border),
            Background = Palette.B(Palette.Surface),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = panel,
        };
        card.PointerEntered += (_, _) => { if (!current) card.Background = Palette.B(Palette.SurfaceHover); };
        card.PointerExited += (_, _) => card.Background = Palette.B(Palette.Surface);
        card.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) app.SetTheme(theme.Name); };
        return card;
    }

    public void Refresh()
    {
        startup.IsOn = app.StartAtLogin;
        var s = app.InputStatus;
        if (!s.Scanned)
        {
            accessTitle.Text = "Looking for keyboards and mice…";
            accessBody.Text = "";
        }
        else if (s.NeedsPermission && InputAccess.IsListedInGroup())
        {
            accessTitle.Text = "One more step";
            accessBody.Text = InputAccess.CanRelaunchWithGroup
                ? "You've been given access. Use the Restart button at the top of the window, or log out and back in."
                : "You've been given access. Use the Finish button at the top of the window, or log out and back in.";
        }
        else if (s.NeedsPermission)
        {
            accessTitle.Text = "Waiting for permission";
            accessBody.Text = "Use the \"Allow access\" button at the top of the window, or run this in a terminal and then log out and back in:\n"
                + InputAccess.ManualCommand;
        }
        else
        {
            accessTitle.Text = $"Listening to {Plural(s.Keyboards, "keyboard")} and {Plural(s.Mice, "mouse", "mice")}";
            accessBody.Text = "Plugged-in keyboards and mice are picked up automatically.";
        }
    }

    static string Plural(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";
}
