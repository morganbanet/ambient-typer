using System.Text.Json;
using Microsoft.Win32;

namespace AmbientTyper;

sealed class Settings
{
    public bool Enabled { get; set; } = true;
    public string Pack { get; set; } = BuiltInPacks.DefaultPackName;
    public float Volume { get; set; } = 0.5f;
    public bool KeyUpSounds { get; set; } = true;
    public bool StereoSpread { get; set; } = true;
    public bool Welcomed { get; set; }
    public bool TrayHintShown { get; set; }

    // Mouse
    public bool MouseEnabled { get; set; } = true;
    public string MousePack { get; set; } = BuiltInPacks.DefaultMousePackName;
    /// <summary>Mouse loudness (the keyboard has its own Volume).</summary>
    public float MouseVolume { get; set; } = 0.8f;
    public bool MouseUpSounds { get; set; } = true;
    public bool MouseWheelSounds { get; set; } = true;

    // Settings tab
    public string ThemeName { get; set; } = AmbientTyper.Theme.DefaultName;
    /// <summary>Apps that stay silent while you type in them (matched by exe file name).</summary>
    public List<ExcludedApp> ExcludedApps { get; set; } = new();
    /// <summary>Also silence mouse clicks over excluded apps.</summary>
    public bool ExcludeMouseToo { get; set; } = true;

    /// <summary>Set once packs from the old "sounds" folder next to the exe have been copied to the data folder.</summary>
    public bool LegacyPacksCopied { get; set; }

    // Window size in 96-DPI units (0 = default).
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AmbientTyper");
    static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

/// <summary>An app that gets no sounds. Exe ("discord.exe") is what is matched; Name and Path are for display.</summary>
sealed record ExcludedApp(string Exe, string Name, string? Path = null);

/// <summary>"Start with Windows" via the per-user Run key (no admin rights needed).</summary>
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "AmbientTyper";

    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s && string.Equals(s, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Turns starting with Windows on or off, for this exe or (from the installer) the given one.</summary>
    public static void Set(bool enabled, string? exePath = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, exePath == null ? Command : $"\"{exePath}\"");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>True when the startup entry launches the given exe.</summary>
    public static bool PointsTo(string exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string s && s.Trim('"').Equals(exePath, StringComparison.OrdinalIgnoreCase);
    }
}
