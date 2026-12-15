using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AmbientTyper;

/// <summary>
/// Installs, updates and uninstalls Ambient Typer for the current user. The setup program is this same exe
/// (named AmbientTyper-Setup.exe): it copies itself to %LOCALAPPDATA%\Programs\Ambient Typer, adds shortcuts and
/// an entry in Windows' installed-apps list. No admin rights are needed. Settings and sound packs live in
/// %APPDATA%\AmbientTyper, so updates never touch them.
/// </summary>
static class Installer
{
    const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AmbientTyper";
    const string ShortcutName = "Ambient Typer.lnk";
    public const string ExitSignalName = @"Local\AmbientTyper.Exit";

    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ambient Typer");
    public static string InstalledExe => Path.Combine(InstallDir, "AmbientTyper.exe");
    static string StartMenuShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);
    static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AmbientTyper");

    public static string Version
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0);
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    /// <summary>True when this exe is the setup program (its file name contains "setup").</summary>
    public static bool IsSetupExe =>
        Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Contains("setup", StringComparison.OrdinalIgnoreCase);

    /// <summary>The installed version, or null if Ambient Typer isn't installed.</summary>
    public static string? InstalledVersion()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath);
        return key?.GetValue("DisplayVersion") is string v && File.Exists(InstalledExe) ? v : null;
    }

    public static bool HasDesktopShortcut => File.Exists(DesktopShortcut);

    public sealed record Options(bool DesktopShortcut, bool StartWithWindows, bool LaunchWhenDone);

    // ---------------------------------------------------------------- install

    public static void Install(Options options, IProgress<string>? status = null)
    {
        string self = Environment.ProcessPath ?? throw new InvalidOperationException("Can't find the setup program's own file.");

        status?.Report("Closing Ambient Typer if it's running…");
        CloseRunningCopies();

        status?.Report("Copying files…");
        Directory.CreateDirectory(InstallDir);
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
            CopyWithRetry(self, InstalledExe);

        status?.Report("Adding shortcuts…");
        // Shortcuts show a themed icon file that the app rewrites when you change themes.
        AppIcon.WriteShortcutIcon(Theme.Find(Settings.Load().ThemeName), refreshExplorer: false);
        string icon = File.Exists(AppIcon.ShortcutIconPath) ? AppIcon.ShortcutIconPath : InstalledExe;
        const string Description = "Keyboard and mouse sound effects while you type";
        ShellLink.Create(StartMenuShortcut, InstalledExe, Description, icon);
        if (options.DesktopShortcut) ShellLink.Create(DesktopShortcut, InstalledExe, Description, icon);
        else TryDelete(DesktopShortcut);

        status?.Report("Registering with Windows…");
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
        {
            key.SetValue("DisplayName", "Ambient Typer");
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", "Ambient Typer");
            key.SetValue("DisplayIcon", InstalledExe);
            key.SetValue("InstallLocation", InstallDir);
            key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{InstalledExe}\" --uninstall --silent");
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        Startup.Set(options.StartWithWindows, InstalledExe);

        if (options.LaunchWhenDone)
        {
            status?.Report("Starting Ambient Typer…");
            Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
        }
        status?.Report("Done");
    }

    static void CopyWithRetry(string from, string to)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Copy(from, to, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(250); // the old copy may still be shutting down
            }
        }
    }

    /// <summary>
    /// Asks every running Ambient Typer to quit (so its exe can be replaced or removed), then waits for it. Copies
    /// from before this signal existed are ended directly. Never touches this process.
    /// </summary>
    public static void CloseRunningCopies()
    {
        try
        {
            using var exit = new EventWaitHandle(false, EventResetMode.ManualReset, ExitSignalName);
            exit.Set();
            var deadline = Environment.TickCount64 + 4000;
            while (Environment.TickCount64 < deadline && RunningCopies().Count > 0) Thread.Sleep(100);
            exit.Reset();
        }
        catch { }

        foreach (var p in RunningCopies())
        {
            try { p.Kill(); p.WaitForExit(3000); } catch { }
            p.Dispose();
        }
    }

    static List<Process> RunningCopies() => Process.GetProcessesByName("AmbientTyper")
        .Where(p => p.Id != Environment.ProcessId).ToList();

    // ---------------------------------------------------------------- uninstall

    public static void Uninstall(bool removeSettingsAndPacks)
    {
        CloseRunningCopies();
        TryDelete(StartMenuShortcut);
        TryDelete(DesktopShortcut);
        if (Startup.PointsTo(InstalledExe)) Startup.Set(false);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false); } catch { }

        if (removeSettingsAndPacks)
        {
            try { if (Directory.Exists(DataDir)) Directory.Delete(DataDir, recursive: true); } catch { }
        }

        bool runningInstalledCopy = string.Equals(Path.GetFullPath(Environment.ProcessPath ?? ""), Path.GetFullPath(InstalledExe),
            StringComparison.OrdinalIgnoreCase);
        if (!runningInstalledCopy)
        {
            TryDelete(InstalledExe);
            try { Directory.Delete(InstallDir); } catch { } // only if empty
            return;
        }

        // A running exe can't delete itself: a hidden helper removes it a moment after we exit. It deletes only our
        // exe, then the folder if (and only if) it's empty.
        string cmd = $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{InstalledExe}\" & rmdir \"{InstallDir}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", cmd)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        });
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

/// <summary>Creates .lnk shortcuts through the Windows shell's IShellLink.</summary>
static class ShellLink
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class CShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int cch, IntPtr fd, int flags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder path, int cch, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
    interface IPersistFile
    {
        void GetClassID(out Guid classId);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, int mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
    }

    public static void Create(string shortcutPath, string target, string description, string iconPath)
    {
        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(target);
            link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            link.SetDescription(description);
            link.SetIconLocation(iconPath, 0);
            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
            ((IPersistFile)link).Save(shortcutPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }
}
