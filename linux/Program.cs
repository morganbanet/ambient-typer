using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;

namespace AmbientTyper;

static class Program
{
    static SingleInstance? instance;
    static bool showWindow;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--version"))
        {
            Console.WriteLine("Ambient Typer " + typeof(Program).Assembly.GetName().Version?.ToString(3));
            return 0;
        }

        // Hidden helper: write the built-in sounds out as WAV files (handy as templates for custom packs).
        if (args.Length >= 1 && args[0] == "--export")
        {
            string dir = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "exported-sounds");
            SoundExporter.ExportBuiltIns(dir);
            Console.WriteLine("Wrote the built-in sounds to " + dir);
            return 0;
        }

        // Hidden helper: report what a pack folder loads as (for troubleshooting custom/Mechvibes packs).
        if (args.Length >= 2 && args[0] == "--check-pack")
        {
            CheckPack(args[1]);
            return 0;
        }

        // Troubleshooting: what keyboards and mice can be heard, and the events coming in for a few seconds.
        if (args.Contains("--diagnose"))
        {
            int i = Array.IndexOf(args, "--diagnose");
            Diagnose(i + 1 < args.Length && int.TryParse(args[i + 1], out int seconds) ? Math.Clamp(seconds, 1, 600) : 6);
            return 0;
        }

        // Started from the app grid, a terminal or after install: open the window. At login: background only.
        bool background = args.Contains(Autostart.BackgroundFlag);
        instance = SingleInstance.TryAcquire();
        if (instance == null)
        {
            // Already running: ask that copy to open its window instead.
            if (!background) SingleInstance.Signal("show");
            return 0;
        }
        showWindow = !background;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "ambient-typer" })
        .WithInterFont()
        .With(new FontManagerOptions { DefaultFamilyName = Palette.BodyFamily })
        .LogToTrace();

    sealed class App : Application
    {
        public override void Initialize()
        {
            Name = "Ambient Typer";
            Styles.Add(new FluentTheme());
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _ = new AppController(desktop, instance!, showWindow);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    /// <summary>--diagnose [seconds]: lists the keyboards, mice and touchpads found, then prints input for a while.</summary>
    static void Diagnose(int seconds)
    {
        Console.WriteLine($"Ambient Typer {typeof(Program).Assembly.GetName().Version?.ToString(3)} for user {Environment.UserName}");
        Console.WriteLine($"In the input group: {(InputAccess.IsListedInGroup() ? "yes" : "no")}");
        using var input = new InputMonitor();
        input.KeyDown += k => Console.WriteLine($"  key down   {KeyCodes.FromKey(k) ?? "?"} (vk 0x{k.Vk:X2})");
        input.KeyUp += k => Console.WriteLine($"  key up     {KeyCodes.FromKey(k) ?? "?"}");
        input.Button += (b, down) => Console.WriteLine($"  mouse {(down ? "down" : "up  ")} {b}");
        input.Tap += b => Console.WriteLine($"  touchpad tap {b}");
        Thread.Sleep(1500);
        var s = input.Status;
        Console.WriteLine($"Keyboards: {s.Keyboards}, mice: {s.Mice}, refused: {s.Denied}{(s.NeedsPermission ? "  (needs permission)" : "")}");
        foreach (var line in input.DeviceSummary()) Console.WriteLine("  " + line);
        using var audio = new AudioEngine();
        Thread.Sleep(500);
        Console.WriteLine("Sound output: " + (audio.Problem ?? "ok"));
        TouchpadSettings.Refresh();
        Thread.Sleep(500);
        Console.WriteLine("Tap to click: " + (TouchpadSettings.TapToClick ? "on" : "off"));
        Console.WriteLine($"Listening for {seconds} seconds...");
        Thread.Sleep(seconds * 1000);
    }

    static void CheckPack(string dir)
    {
        var o = Console.Out;
        try
        {
            var pack = MechvibesPack.IsMechvibesFolder(dir) ? MechvibesPack.Load(dir) : null;
            if (pack == null) { o.WriteLine("Not a Mechvibes pack (no config.json)."); return; }
            o.WriteLine($"Name: {pack.Name}  |  {pack.Description}  |  gain {pack.Gain}");
            o.WriteLine($"Pools: keys {pack.Keys.Count}, ups {pack.KeyUps.Count}, space {pack.Space.Count}, enter {pack.Enter.Count}, backspace {pack.Backspace.Count}");
            static string Ms(float[]? c) => c == null ? "-" : $"{c.Length * 1000.0 / AudioEngine.SampleRate:F0}ms";
            var rng = new Random(1);
            foreach (var (label, code) in new[] { ("A", 30), ("B", 48), ("Space", 57), ("Enter", 28), ("NumpadEnter", 96), ("ArrowUp", 103), ("RightCtrl", 97), ("F5", 63) })
            {
                var key = EvdevKeys.ToKeyInfo(code);
                string? name = KeyCodes.FromKey(key);
                bool mapped = name != null && pack.PerKey.ContainsKey(name);
                o.WriteLine($"  {label,-12} -> {name ?? "?",-12} {(mapped ? "per-key " : "fallback")}  down {Ms(pack.PickDown(key, rng))}  up {Ms(pack.PickUp(key, rng))}");
            }
        }
        catch (Exception ex)
        {
            o.WriteLine("FAILED: " + ex.Message);
        }
    }
}
