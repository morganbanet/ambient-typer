using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AmbientTyper;

/// <summary>
/// Works out which app a key press or click is going to, so excluded apps can stay silent. Runs inside the input
/// hooks, so lookups are cached per window: the expensive part (opening the process) happens once per window.
/// </summary>
static class AppFilter
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    const uint GA_ROOT = 2, GW_OWNER = 4, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;

    static IntPtr cachedWindow;
    static string? cachedPath;

    /// <summary>Full path of the exe that owns the foreground window (where typing goes), or null.</summary>
    public static string? ForegroundApp() => AppOf(GetForegroundWindow());

    /// <summary>Full path of the exe whose window is under the mouse pointer, or null.</summary>
    public static string? AppUnderCursor() =>
        GetCursorPos(out var p) ? AppOf(GetAncestor(WindowFromPoint(p), GA_ROOT)) : null;

    static string? AppOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        if (hwnd == cachedWindow) return cachedPath;
        string? path = PathOfWindow(hwnd);
        // Store apps run inside ApplicationFrameHost; the real app owns one of its child windows.
        if (path != null && Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            GetWindowThreadProcessId(hwnd, out uint hostPid);
            string? inner = null;
            EnumChildWindows(hwnd, (child, _) =>
            {
                GetWindowThreadProcessId(child, out uint pid);
                if (pid == hostPid) return true;
                inner = PathOfProcess(pid);
                return inner == null;
            }, IntPtr.Zero);
            path = inner ?? path;
        }
        cachedWindow = hwnd;
        cachedPath = path;
        return path;
    }

    static string? PathOfWindow(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == 0 ? null : PathOfProcess(pid);
    }

    static string? PathOfProcess(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// <summary>True when the exe at this path is on the excluded list.</summary>
    public static bool IsExcluded(string? path, IReadOnlyList<ExcludedApp> excluded)
    {
        if (path == null || excluded.Count == 0) return false;
        string exe = Path.GetFileName(path);
        foreach (var app in excluded)
            if (exe.Equals(app.Exe, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>A friendly name for an exe: its file description ("Discord"), else the file name without ".exe".</summary>
    public static string DisplayName(string path)
    {
        try
        {
            string? desc = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(desc)) return desc;
        }
        catch { }
        return Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>Apps that currently have a normal window open (for the "Add app" menu), most recent first.</summary>
    public static List<(string Path, string Name)> RunningApps()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<(string, string)>();
        string self = Environment.ProcessPath ?? "";
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero || GetWindowTextLength(hwnd) == 0) return true;
            if ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
            string? path = AppOf(hwnd);
            if (path == null || path.Equals(self, StringComparison.OrdinalIgnoreCase)) return true;
            string exe = Path.GetFileName(path);
            if (exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) ||
                exe.Equals("TextInputHost.exe", StringComparison.OrdinalIgnoreCase) ||
                exe.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return true;
            if (seen.Add(exe)) result.Add((path, DisplayName(path)));
            return true;
        }, IntPtr.Zero);
        cachedWindow = IntPtr.Zero; // AppOf was used for many windows; don't keep a stale answer around
        return result;
    }
}
