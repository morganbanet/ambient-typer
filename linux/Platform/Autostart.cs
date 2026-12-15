namespace AmbientTyper;

/// <summary>"Start when you log in" via an XDG autostart entry (~/.config/autostart), which GNOME and others honour.</summary>
static class Autostart
{
    /// <summary>Passed by the autostart entry so logging in starts the app quietly in the tray (no window).</summary>
    public const string BackgroundFlag = "--background";

    static string EntryPath => Path.Combine(LinuxPaths.ConfigHome, "autostart", "ambient-typer.desktop");

    public static bool IsEnabled
    {
        get
        {
            try
            {
                if (!File.Exists(EntryPath)) return false;
                string text = File.ReadAllText(EntryPath);
                return !text.Contains("Hidden=true", StringComparison.OrdinalIgnoreCase)
                    && !text.Contains("X-GNOME-Autostart-enabled=false", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Set(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(EntryPath)) File.Delete(EntryPath);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
        File.WriteAllText(EntryPath,
            $"""
            [Desktop Entry]
            Type=Application
            Name=Ambient Typer
            Comment=Keyboard and mouse sounds, everywhere you type and click
            Exec={LinuxPaths.LaunchCommand} {BackgroundFlag}
            Icon=ambient-typer
            Terminal=false
            X-GNOME-Autostart-enabled=true

            """);
    }
}
