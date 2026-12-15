using System.Diagnostics;

namespace AmbientTyper;

/// <summary>
/// Whether the desktop turns touchpad taps into clicks (Ubuntu's Settings → Mouse &amp; Touchpad → Tap to Click), so
/// taps only make a sound when they really click. Read from GNOME's settings and checked again every so often; on
/// desktops without them, taps are assumed to click.
/// </summary>
static class TouchpadSettings
{
    const int RecheckMs = 10_000;

    static volatile bool tapToClick = true;
    static long checkedAt = long.MinValue / 2;
    static int checking;

    /// <summary>The last known setting. Reading it starts a fresh check in the background when it's getting old.</summary>
    public static bool TapToClick
    {
        get
        {
            if (Environment.TickCount64 - Interlocked.Read(ref checkedAt) > RecheckMs) Refresh();
            return tapToClick;
        }
    }

    /// <summary>Checks the setting again in the background.</summary>
    public static void Refresh()
    {
        if (Interlocked.Exchange(ref checking, 1) == 1) return;
        Interlocked.Exchange(ref checkedAt, Environment.TickCount64);
        Task.Run(() =>
        {
            try { tapToClick = Read() ?? true; }
            catch { }
            finally { Volatile.Write(ref checking, 0); }
        });
    }

    /// <summary>GNOME's tap-to-click setting, or null when there's no GNOME setting to read.</summary>
    static bool? Read()
    {
        if (!Desktop.HasProgram("gsettings")) return null;
        var psi = new ProcessStartInfo("gsettings") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "get", "org.gnome.desktop.peripherals.touchpad", "tap-to-click" }) psi.ArgumentList.Add(arg);
        using var p = Process.Start(psi);
        if (p == null) return null;
        string output = p.StandardOutput.ReadToEnd().Trim();
        if (!p.WaitForExit(3000) || p.ExitCode != 0) return null;
        return output switch { "true" => true, "false" => false, _ => null };
    }
}
