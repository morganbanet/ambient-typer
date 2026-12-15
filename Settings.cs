using System.Text.Json;

namespace AmbientTyper;

sealed class Settings
{
    public bool Enabled { get; set; } = true;
    public string Pack { get; set; } = DefaultPacks.KeyboardName;
    public float Volume { get; set; } = 0.5f;
    public bool KeyUpSounds { get; set; } = true;
    public bool StereoSpread { get; set; } = false;
    public bool Welcomed { get; set; }
    public bool TrayHintShown { get; set; }

    // Mouse
    public bool MouseEnabled { get; set; } = true;
    public string MousePack { get; set; } = DefaultPacks.MouseName;
    /// <summary>Mouse loudness (the keyboard has its own Volume).</summary>
    public float MouseVolume { get; set; } = 0.8f;
    public bool MouseUpSounds { get; set; } = true;
    public bool MouseWheelSounds { get; set; } = true;
#if LINUX
    /// <summary>Touchpad taps that click (tap-to-click) make a click sound too. Windows hears those as real clicks.</summary>
    public bool TouchpadTapSounds { get; set; } = true;
#endif

    // Settings tab
    public string ThemeName { get; set; } = AmbientTyper.Theme.DefaultName;
    /// <summary>Apps that stay silent while you type in them (matched by exe file name).</summary>
    public List<ExcludedApp> ExcludedApps { get; set; } = new();
    /// <summary>Also silence mouse clicks over excluded apps.</summary>
    public bool ExcludeMouseToo { get; set; } = true;

    /// <summary>Set once packs from the old "sounds" folder next to the exe have been copied to the data folder.</summary>
    public bool LegacyPacksCopied { get; set; }

#if LINUX
    /// <summary>
    /// Set once "Start when you log in" has been turned on by default (Linux turns it on at first run; on Windows the
    /// installer asks). After that it's left to the user, even if they turn it off.
    /// </summary>
    public bool LoginStartDefaultApplied { get; set; }
#endif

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
