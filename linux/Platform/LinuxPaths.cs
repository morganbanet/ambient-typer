namespace AmbientTyper;

/// <summary>Where things live on Linux, following the XDG base-directory conventions.</summary>
static class LinuxPaths
{
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    static string Xdg(string variable, string fallback)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return !string.IsNullOrEmpty(value) && Path.IsPathRooted(value) ? value : Path.Combine(Home, fallback);
    }

    /// <summary>Sound packs: ~/.local/share/ambient-typer. (Settings use ~/.config/AmbientTyper, see Settings.cs.)</summary>
    public static string DataDir => Path.Combine(Xdg("XDG_DATA_HOME", ".local/share"), "ambient-typer");

    public static string ConfigHome => Xdg("XDG_CONFIG_HOME", ".config");

    /// <summary>Per-session folder for the single-instance lock and socket.</summary>
    public static string RuntimeDir
    {
        get
        {
            string? dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : Path.GetTempPath();
        }
    }

    /// <summary>The command that starts this app: "ambient-typer" when installed from the .deb, else this executable.</summary>
    public static string LaunchCommand
    {
        get
        {
            string exe = Environment.ProcessPath ?? "ambient-typer";
            if (exe.StartsWith("/opt/ambient-typer/", StringComparison.Ordinal) && File.Exists("/usr/bin/ambient-typer"))
                return "ambient-typer";
            return exe.Contains(' ') ? $"\"{exe}\"" : exe;
        }
    }
}
