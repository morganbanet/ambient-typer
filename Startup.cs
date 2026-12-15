using Microsoft.Win32;

namespace AmbientTyper;

/// <summary>"Start with Windows" via the per-user Run key (no admin rights needed).</summary>
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "AmbientTyper";
    // Where Task Manager records whether a startup entry is enabled. Left behind, it shows up there as a blank entry.
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>Passed by the startup entry so signing in starts the app quietly in the tray (no window).</summary>
    public const string BackgroundFlag = "--background";

    static string CommandFor(string exePath) => $"\"{exePath}\" {BackgroundFlag}";

    /// <summary>The exe path the startup entry launches, or null if there's no entry.</summary>
    static string? EntryPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(ValueName) is not string s || s.Length == 0) return null;
        s = s.Trim();
        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            return end > 0 ? s[1..end] : s.Trim('"');
        }
        int space = s.IndexOf(" --", StringComparison.Ordinal);
        return space > 0 ? s[..space] : s;
    }

    public static bool IsEnabled => PointsTo(Environment.ProcessPath ?? "");

    /// <summary>Turns starting with Windows on or off, for this exe or (from the installer) the given one.</summary>
    public static void Set(bool enabled, string? exePath = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, CommandFor(exePath ?? Environment.ProcessPath!));
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            RemoveApproval();
        }
    }

    static void RemoveApproval()
    {
        try
        {
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    /// <summary>True when the startup entry launches the given exe.</summary>
    public static bool PointsTo(string exePath) =>
        EntryPath() is { } path && path.Equals(exePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds the background flag to a startup entry for this exe written by version 1.2.0 or earlier.</summary>
    public static void UpgradeEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            string exe = Environment.ProcessPath ?? "";
            if (key?.GetValue(ValueName) is string s && PointsTo(exe) && !s.Contains(BackgroundFlag, StringComparison.Ordinal))
                Set(true);
            // An enabled/disabled record with no startup entry (left by an older uninstall) shows in Task Manager
            // as a blank "AmbientTyper" row.
            if (key?.GetValue(ValueName) == null) RemoveApproval();
        }
        catch { }
    }
}
