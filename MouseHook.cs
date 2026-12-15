using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>
/// System-wide low-level mouse hook. Reports button presses/releases and wheel ticks using Mechvibes'
/// names ("MouseLeft", "MouseWheelUp", …). Pointer movement is ignored and nothing is stored.
/// Must be created on a thread with a message loop (the UI thread).
/// </summary>
sealed class MouseHook : IDisposable
{
    const int WH_MOUSE_LL = 14;
    const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205,
        WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_MOUSEWHEEL = 0x020A, WM_XBUTTONDOWN = 0x020B, WM_XBUTTONUP = 0x020C;

    delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? lpModuleName);

    readonly LowLevelMouseProc proc; // keep a reference so the GC doesn't collect the callback
    IntPtr handle;

    /// <summary>(button code, isDown). Wheel ticks arrive as a single "down".</summary>
    public event Action<string, bool>? Button;

    public MouseHook()
    {
        proc = HookProc;
        handle = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0);
        if (handle == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            // Mouse moves are by far the most common message: bail out before touching anything else.
            if (msg is >= WM_LBUTTONDOWN and <= WM_XBUTTONUP)
            {
                try
                {
                    // MSLLHOOKSTRUCT: POINT pt (8 bytes), DWORD mouseData, ...
                    int high = (short)(Marshal.ReadInt32(lParam, 8) >> 16);
                    switch (msg)
                    {
                        case WM_LBUTTONDOWN: Button?.Invoke("MouseLeft", true); break;
                        case WM_LBUTTONUP: Button?.Invoke("MouseLeft", false); break;
                        case WM_RBUTTONDOWN: Button?.Invoke("MouseRight", true); break;
                        case WM_RBUTTONUP: Button?.Invoke("MouseRight", false); break;
                        case WM_MBUTTONDOWN: Button?.Invoke("MouseMiddle", true); break;
                        case WM_MBUTTONUP: Button?.Invoke("MouseMiddle", false); break;
                        case WM_XBUTTONDOWN: Button?.Invoke(high == 2 ? "Mouse5" : "Mouse4", true); break;
                        case WM_XBUTTONUP: Button?.Invoke(high == 2 ? "Mouse5" : "Mouse4", false); break;
                        case WM_MOUSEWHEEL: if (high != 0) Button?.Invoke(high > 0 ? "MouseWheelUp" : "MouseWheelDown", true); break;
                    }
                }
                catch
                {
                    // Never let an exception escape into the native hook chain.
                }
            }
        }
        return CallNextHookEx(handle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(handle);
            handle = IntPtr.Zero;
        }
    }
}
