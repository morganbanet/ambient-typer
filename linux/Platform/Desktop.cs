using System.Diagnostics;

namespace AmbientTyper;

/// <summary>Small helpers for talking to the desktop: opening folders/links and showing notifications.</summary>
static class Desktop
{
    /// <summary>Opens a folder or URL with the user's default app (xdg-open).</summary>
    public static bool Open(string target)
    {
        try
        {
            var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
            psi.ArgumentList.Add(target);
            using var p = Process.Start(psi);
            return p != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Shows a desktop notification (notify-send, part of a standard Ubuntu desktop). Quietly does nothing without it.</summary>
    public static void Notify(string title, string body)
    {
        try
        {
            var psi = new ProcessStartInfo("notify-send") { UseShellExecute = false };
            foreach (string arg in new[] { "--app-name=Ambient Typer", "--icon=ambient-typer", title, body }) psi.ArgumentList.Add(arg);
            using var p = Process.Start(psi);
        }
        catch { }
    }

    /// <summary>Runs a program and waits for it. Returns the exit code, or -1 if it couldn't be started.</summary>
    public static async Task<int> RunAsync(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            using var p = Process.Start(psi);
            if (p == null) return -1;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch
        {
            return -1;
        }
    }

    /// <summary>True when the program is on the PATH.</summary>
    public static bool HasProgram(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, name)));
}
