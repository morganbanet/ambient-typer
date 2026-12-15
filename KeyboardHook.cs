using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>A key event: Windows virtual-key code plus the physical scan code.</summary>
readonly record struct KeyInfo(int Vk, int Scan, bool Extended);

/// <summary>
/// System-wide low-level keyboard hook. Only reports *that* a key went down/up and its virtual-key
/// code; nothing is stored or logged. Must be created on a thread with a message loop (the UI thread).
/// </summary>
sealed class KeyboardHook : IDisposable
{
    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;

    // If a "down" arrives for a key we think is already held and it has been quiet this long,
    // we probably missed its key-up (e.g. while an elevated window had focus), so treat it as a new press.
    const long StaleHeldKeyMs = 1200;

    delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? lpModuleName);

    readonly LowLevelKeyboardProc proc; // keep a reference so the GC doesn't collect the callback
    readonly bool[] held = new bool[256];
    readonly long[] lastEvent = new long[256];
    IntPtr handle;

    public event Action<KeyInfo>? KeyDown;
    public event Action<KeyInfo>? KeyUp;

    public KeyboardHook()
    {
        proc = HookProc;
        handle = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
        if (handle == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                int msg = (int)wParam;
                // KBDLLHOOKSTRUCT: vkCode, scanCode, flags, ...
                int vk = Marshal.ReadInt32(lParam) & 0xFF;
                int scan = Marshal.ReadInt32(lParam, 4) & 0xFF;
                bool extended = (Marshal.ReadInt32(lParam, 8) & 0x01) != 0; // LLKHF_EXTENDED
                var key = new KeyInfo(vk, scan, extended);
                long now = Environment.TickCount64;

                if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
                {
                    bool isAutoRepeat = held[vk] && now - lastEvent[vk] < StaleHeldKeyMs;
                    held[vk] = true;
                    lastEvent[vk] = now;
                    if (!isAutoRepeat) KeyDown?.Invoke(key);
                }
                else if (msg is WM_KEYUP or WM_SYSKEYUP)
                {
                    bool wasHeld = held[vk];
                    held[vk] = false;
                    lastEvent[vk] = now;
                    if (wasHeld) KeyUp?.Invoke(key);
                }
            }
            catch
            {
                // Never let an exception escape into the native hook chain.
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
