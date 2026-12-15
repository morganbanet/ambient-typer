using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace AmbientTyper;

/// <summary>
/// The icon in the top bar (a StatusNotifierItem, which Ubuntu shows through its AppIndicator extension) and its menu.
/// Desktops without a tray simply don't show it; the app is still reachable by launching it again.
/// </summary>
sealed class TrayManager : IDisposable
{
    readonly AppController app;
    readonly TrayIcon? tray;
    string menuSignature = "";
    string iconKey = "";

    public TrayManager(AppController app)
    {
        this.app = app;
        try
        {
            tray = new TrayIcon { ToolTipText = "Ambient Typer" };
            tray.Clicked += (_, _) => app.ShowWindow();
            if (Application.Current != null) TrayIcon.SetIcons(Application.Current, new TrayIcons { tray });
            Update();
        }
        catch
        {
            tray = null; // no tray support: fine
        }
    }

    public void Update()
    {
        if (tray == null) return;
        var s = app.Settings;

        string key = Palette.Current.Name + s.Enabled;
        if (key != iconKey)
        {
            iconKey = key;
            string file = $"{Palette.Current.Name.ToLowerInvariant()}-tray{(s.Enabled ? "" : "-muted")}.png";
            tray.Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ambient-typer/Assets/icons/" + file)));
        }
        tray.ToolTipText = $"Ambient Typer — {app.CurrentPack.Name}{(s.Enabled ? "" : " (muted)")}";

        string signature = string.Join("|", app.Packs.Select(p => p.Name)) + $"#{app.CurrentPack.Name}#{s.Enabled}#{s.MouseEnabled}#{Math.Round(s.Volume * 100)}";
        if (signature == menuSignature) return;
        menuSignature = signature;
        tray.Menu = BuildMenu();
    }

    NativeMenu BuildMenu()
    {
        var s = app.Settings;
        var menu = new NativeMenu();
        menu.Add(Item("Open Ambient Typer", app.ShowWindow));
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Check("Sounds on", s.Enabled, () => app.SetEnabled(!app.Settings.Enabled)));
        menu.Add(Check("Mouse click sounds", s.MouseEnabled, () => app.SetMouseEnabled(!app.Settings.MouseEnabled)));

        var packs = new NativeMenu();
        foreach (var p in app.Packs)
        {
            var pack = p;
            packs.Add(Check(p.IsCustom ? $"{p.Name} (custom)" : p.Name, p == app.CurrentPack, () => app.SelectPack(pack)));
        }
        packs.Add(new NativeMenuItemSeparator());
        packs.Add(Item("Open custom sounds folder…", () => app.OpenSoundsFolder()));
        packs.Add(Item("Reload sound packs", () => _ = app.ReloadPacksAsync()));
        menu.Add(new NativeMenuItem("Sound pack") { Menu = packs });

        var volume = new NativeMenu();
        int current = (int)Math.Round(s.Volume * 100);
        foreach (int pct in AppController.VolumeSteps)
        {
            int value = pct;
            volume.Add(Check($"{pct}%", pct == current, () => app.SetVolume(value / 100f, preview: true)));
        }
        menu.Add(new NativeMenuItem("Keyboard volume") { Menu = volume });

        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item("Quit", app.Quit));
        return menu;
    }

    static NativeMenuItem Item(string text, Action onClick)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => onClick();
        return item;
    }

    static NativeMenuItem Check(string text, bool on, Action onClick)
    {
        var item = Item(text, onClick);
        item.ToggleType = NativeMenuItemToggleType.CheckBox;
        item.IsChecked = on;
        return item;
    }

    public void Dispose()
    {
        if (tray == null) return;
        tray.IsVisible = false;
        tray.Dispose();
    }
}
