namespace AmbientTyper;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // Hidden helper: write the built-in sounds out as WAV files (handy as templates for custom packs).
        if (args.Length >= 1 && args[0] == "--export")
        {
            string dir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "exported-sounds");
            SoundExporter.ExportBuiltIns(dir);
            return 0;
        }

        // Hidden helper: write the app icon (.ico) in a theme, used to make the exe's own icon.
        if (args.Length >= 2 && args[0] == "--write-icon")
        {
            Theme.Apply(args.Length > 2 ? args[2] : null);
            File.WriteAllBytes(args[1], AppIcon.BuildIco(Theme.Current));
            return 0;
        }

        // Hidden helper: write the app and tray icons in every theme as PNGs, for the Linux app (linux/Assets/icons).
        if (args.Length >= 2 && args[0] == "--write-icon-pngs")
        {
            Directory.CreateDirectory(args[1]);
            foreach (var theme in Theme.All)
            {
                string name = theme.Name.ToLowerInvariant();
                foreach (int size in new[] { 16, 24, 32, 48, 64, 128, 256 })
                    using (var bmp = AppIcon.Render(size, theme, tile: size >= 32))
                        bmp.Save(Path.Combine(args[1], $"{name}-{size}.png"), System.Drawing.Imaging.ImageFormat.Png);
                foreach (bool muted in new[] { false, true })
                    using (var bmp = AppIcon.Render(48, theme, tile: false, muted))
                        bmp.Save(Path.Combine(args[1], $"{name}-tray{(muted ? "-muted" : "")}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            return 0;
        }

        // Hidden helper: report what a pack folder loads as (for troubleshooting custom/Mechvibes packs).
        if (args.Length >= 2 && args[0] == "--check-pack")
        {
            CheckPack(args[1]);
            return 0;
        }

        bool silent = args.Contains("--silent");
        if (args.Contains("--uninstall")) return SetupWindow.RunUninstall(silent);
        if (args.Contains("--install") || Installer.IsSetupExe) return SetupWindow.RunInstall(silent);

        using var mutex = new Mutex(true, @"Local\AmbientTyper.SingleInstance", out bool isFirstInstance);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AmbientTyper.ShowWindow");
        // Started from the Start menu, a shortcut or the installer: open the window. At sign-in: tray only.
        bool background = args.Contains(Startup.BackgroundFlag);
        if (!isFirstInstance)
        {
            // Already running: ask that instance to open its window instead.
            if (!background) showSignal.Set();
            return 1;
        }

        // The installer sets this to close us before replacing or removing the exe.
        using var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Installer.ExitSignalName);
        exitSignal.Reset();

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(showSignal, exitSignal, showWindow: !background));
        return 0;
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
            var probes = new (string label, KeyInfo key)[]
            {
                ("A", new(0x41, 0x1E, false)), ("B", new(0x42, 0x30, false)), ("Space", new(0x20, 0x39, false)),
                ("Enter", new(0x0D, 0x1C, false)), ("NumpadEnter", new(0x0D, 0x1C, true)), ("ArrowUp", new(0x26, 0x48, true)),
                ("RightCtrl", new(0xA3, 0x1D, true)), ("F5 (unmapped?)", new(0x74, 0x3F, false)), ("Injected A, no scan", new(0x41, 0, false)),
            };
            var rng = new Random(1);
            foreach (var (label, key) in probes)
            {
                string? code = KeyCodes.FromKey(key);
                bool mapped = code != null && pack.PerKey.ContainsKey(code);
                o.WriteLine($"  {label,-20} -> {code ?? "?",-12} {(mapped ? "per-key " : "fallback")}  down {Ms(pack.PickDown(key, rng))}  up {Ms(pack.PickUp(key, rng))}");
            }
        }
        catch (Exception ex)
        {
            o.WriteLine("FAILED: " + ex.Message);
        }
    }
}
