using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>What the input monitor can currently hear.</summary>
sealed record InputStatus(int Keyboards, int Mice, int Denied, bool Scanned = true)
{
    /// <summary>There are keyboards/mice, but the user isn't allowed to read any of them.</summary>
    public bool NeedsPermission => Denied > 0 && Keyboards == 0;
}

/// <summary>
/// Listens to every keyboard and mouse through the kernel's event devices (/dev/input/event*), which works the same
/// under Wayland and X11. Only reports *that* a key or button went down/up; nothing is stored or logged. The devices
/// are opened read-only and shared, so other programs keep receiving everything as normal.
///
/// Reading them needs membership of the "input" group (see InputAccess). Events are raised on a background thread.
/// </summary>
sealed unsafe class InputMonitor : IDisposable
{
    const int O_RDONLY = 0, O_NONBLOCK = 0x800, O_CLOEXEC = 0x80000;
    const short POLLIN = 0x1, POLLERR = 0x8, POLLHUP = 0x10, POLLNVAL = 0x20;
    const int EINTR = 4, EAGAIN = 11, EACCES = 13, EPERM = 1;
    const ushort EV_KEY = 1, EV_REL = 2;
    const ushort REL_WHEEL = 8;
    const int KEY_A = 30, KEY_Z = 44, KEY_KP0 = 82, BTN_LEFT = 0x110;
    const int INPUT_PROP_DIRECT = 1; // a touchscreen or drawing tablet, not a touchpad
    const int RescanMs = 2000;
    /// <summary>Touchpad taps this soon after a key press are ignored, like the desktop's "disable while typing".</summary>
    const long TapAfterTypingMs = 300;

    [StructLayout(LayoutKind.Sequential)]
    struct PollFd { public int Fd; public short Events; public short Revents; }

    // struct input_event on 64-bit Linux: struct timeval (2 x long), __u16 type, __u16 code, __s32 value.
    [StructLayout(LayoutKind.Sequential)]
    struct InputEvent { public long Sec, Usec; public ushort Type, Code; public int Value; }

    [DllImport("libc", SetLastError = true)] static extern int open(string path, int flags);
    [DllImport("libc")] static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] static extern nint read(int fd, void* buffer, nint count);
    [DllImport("libc", SetLastError = true)] static extern int poll(PollFd* fds, nuint count, int timeoutMs);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint request, void* arg);

    // struct input_absinfo, read with EVIOCGABS(axis) = _IOR('E', 0x40 + axis, struct input_absinfo).
    [StructLayout(LayoutKind.Sequential)]
    struct AbsInfo { public int Value, Minimum, Maximum, Fuzz, Flat, Resolution; }
    static nuint EVIOCGABS(int axis) => (nuint)(0x80000000u | ((uint)sizeof(AbsInfo) << 16) | ('E' << 8) | (uint)(0x40 + axis));

    sealed class Device
    {
        public required string Node { get; init; }    // "event3"
        public required string Name { get; init; }
        public bool IsKeyboard { get; init; }
        public bool IsMouse { get; init; }
        public bool IsTouchpad { get; init; }
        public int Fd = -1;
        public TapDetector? Taps;
    }

    readonly Dictionary<string, Device> openDevices = new();
    readonly HashSet<string> denied = new();
    readonly bool[] held = new bool[256];
    long lastKeyDownAt = long.MinValue / 2;
    readonly Thread thread;
    volatile bool disposed;
    long lastScan;
    volatile bool rescanNow = true;
    volatile string[] summary = [];

    /// <summary>A key went down (auto-repeat is ignored).</summary>
    public event Action<KeyInfo>? KeyDown;
    public event Action<KeyInfo>? KeyUp;
    /// <summary>(button code, isDown) using Mechvibes' names ("MouseLeft", "MouseWheelUp", …). Wheel ticks arrive as a "down".</summary>
    public event Action<string, bool>? Button;
    /// <summary>
    /// A touchpad tap that the desktop turns into a click ("MouseLeft", "MouseRight" or "MouseMiddle"). The touchpad
    /// reports only the touch, so this comes from <see cref="TapDetector"/> rather than <see cref="Button"/>.
    /// </summary>
    public event Action<string>? Tap;
    /// <summary>The set of devices, or our access to them, changed.</summary>
    public event Action<InputStatus>? StatusChanged;

    public InputStatus Status { get; private set; } = new(0, 0, 0, Scanned: false);

    public InputMonitor()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Input monitor" };
        thread.Start();
    }

    /// <summary>Forgets which devices were refused, so the next scan tries them again (after access was granted).</summary>
    public void Retry() { lock (denied) denied.Clear(); rescanNow = true; }

    /// <summary>One line per keyboard/mouse found at the last scan, for --diagnose.</summary>
    public IReadOnlyList<string> DeviceSummary() => summary;

    void Run()
    {
        var fds = new PollFd[16];
        var devices = new Device[16];
        var events = new InputEvent[64];
        while (!disposed)
        {
            try
            {
                if (rescanNow || Environment.TickCount64 - lastScan >= RescanMs) Rescan();

                int n = 0;
                foreach (var d in openDevices.Values)
                {
                    if (n == fds.Length) { Array.Resize(ref fds, n * 2); Array.Resize(ref devices, n * 2); }
                    fds[n] = new PollFd { Fd = d.Fd, Events = POLLIN };
                    devices[n++] = d;
                }

                int ready;
                fixed (PollFd* p = fds) ready = poll(p, (nuint)n, 500);
                if (ready <= 0) continue; // timeout, or EINTR

                for (int i = 0; i < n; i++)
                {
                    if (fds[i].Revents == 0) continue;
                    if ((fds[i].Revents & POLLIN) != 0 && ReadEvents(devices[i], events)) continue;
                    if ((fds[i].Revents & (POLLERR | POLLHUP | POLLNVAL)) != 0 || (fds[i].Revents & POLLIN) != 0)
                        Drop(devices[i]); // unplugged
                }
            }
            catch
            {
                // Never let a bad event or device take the listener down.
                Thread.Sleep(200);
            }
        }
        foreach (var d in openDevices.Values) close(d.Fd);
        openDevices.Clear();
    }

    /// <summary>Reads what's waiting on one device. False when the device has gone away.</summary>
    bool ReadEvents(Device d, InputEvent[] events)
    {
        while (true)
        {
            nint got;
            fixed (InputEvent* p = events) got = read(d.Fd, p, events.Length * sizeof(InputEvent));
            if (got < 0)
            {
                int errno = Marshal.GetLastPInvokeError();
                return errno is EAGAIN or EINTR;
            }
            if (got == 0) return false;
            int count = (int)(got / sizeof(InputEvent));
            for (int i = 0; i < count; i++) Handle(d, events[i]);
            if (count < events.Length) return true;
        }
    }

    void Handle(Device d, InputEvent e)
    {
        if (d.Taps != null)
        {
            bool justTyped = Environment.TickCount64 - lastKeyDownAt < TapAfterTypingMs;
            if (d.Taps.Feed(e.Type, e.Code, e.Value, e.Sec * 1_000_000 + e.Usec, ignoreNewTouch: justTyped) is { } tap)
                Tap?.Invoke(tap);
        }

        if (e.Type == EV_KEY)
        {
            int code = e.Code;
            if (code < 256 && d.IsKeyboard)
            {
                if (e.Value == 1)
                {
                    held[code] = true;
                    lastKeyDownAt = Environment.TickCount64;
                    KeyDown?.Invoke(EvdevKeys.ToKeyInfo(code));
                }
                else if (e.Value == 0 && held[code])
                {
                    held[code] = false;
                    KeyUp?.Invoke(EvdevKeys.ToKeyInfo(code));
                }
                // Value 2 is auto-repeat: silent, like holding a real key.
            }
            else if (d.IsMouse && e.Value is 0 or 1 && MouseButton(code) is { } button)
            {
                Button?.Invoke(button, e.Value == 1);
            }
        }
        else if (e.Type == EV_REL && e.Code == REL_WHEEL && d.IsMouse && e.Value != 0)
        {
            Button?.Invoke(e.Value > 0 ? "MouseWheelUp" : "MouseWheelDown", true);
        }
    }

    static string? MouseButton(int code) => code switch
    {
        0x110 => "MouseLeft",
        0x111 => "MouseRight",
        0x112 => "MouseMiddle",
        0x113 or 0x116 => "Mouse4", // BTN_SIDE / BTN_BACK
        0x114 or 0x115 => "Mouse5", // BTN_EXTRA / BTN_FORWARD
        _ => null,
    };

    /// <summary>Opens newly plugged-in keyboards and mice, using the kernel's device list.</summary>
    void Rescan()
    {
        rescanNow = false;
        lastScan = Environment.TickCount64;
        var found = ReadDeviceList();
        bool changed = false;

        foreach (var node in openDevices.Keys.Where(k => !found.ContainsKey(k)).ToList())
        {
            Drop(openDevices[node], notify: false);
            changed = true;
        }

        int deniedNow = 0;
        foreach (var (node, info) in found)
        {
            if (openDevices.ContainsKey(node)) continue;
            lock (denied)
            {
                if (denied.Contains(node)) { deniedNow++; continue; }
            }
            int fd = open("/dev/input/" + node, O_RDONLY | O_NONBLOCK | O_CLOEXEC);
            if (fd < 0)
            {
                int errno = Marshal.GetLastPInvokeError();
                if (errno is EACCES or EPERM) { lock (denied) denied.Add(node); deniedNow++; changed = true; }
                continue;
            }
            info.Fd = fd;
            if (info.IsTouchpad) info.Taps = CreateTapDetector(fd);
            openDevices[node] = info;
            changed = true;
        }

        summary = found.Values.Select(d =>
        {
            string kind = d.IsTouchpad ? "touchpad" : d.IsKeyboard && d.IsMouse ? "keyboard+mouse" : d.IsKeyboard ? "keyboard" : "mouse";
            string state = openDevices.ContainsKey(d.Node) ? "listening" : "no permission";
            return $"{d.Node,-8} {kind,-15} {state,-14} {d.Name}";
        }).ToArray();

        var status = new InputStatus(openDevices.Values.Count(d => d.IsKeyboard), openDevices.Values.Count(d => d.IsMouse), deniedNow);
        if (changed || status != Status)
        {
            Status = status;
            StatusChanged?.Invoke(status);
        }
    }

    /// <summary>Sets up tap detection for a touchpad, using its size and resolution.</summary>
    static TapDetector CreateTapDetector(int fd)
    {
        AbsInfo x = default, y = default;
        ioctl(fd, EVIOCGABS(TapDetector.ABS_X), &x);
        ioctl(fd, EVIOCGABS(TapDetector.ABS_Y), &y);
        return new TapDetector(x.Resolution, y.Resolution, x.Maximum - x.Minimum, y.Maximum - y.Minimum);
    }

    void Drop(Device d, bool notify = true)
    {
        close(d.Fd);
        openDevices.Remove(d.Node);
        if (notify) rescanNow = true; // rescan right away so the status updates
    }

    /// <summary>
    /// Parses /proc/bus/input/devices for event nodes that are keyboards (they have letter or numpad keys), mice
    /// (they have a left button or a scroll wheel) or touchpads (finger touches with a position, not a touchscreen). Power buttons, media-key-only devices and so on are skipped.
    /// </summary>
    static Dictionary<string, Device> ReadDeviceList()
    {
        var result = new Dictionary<string, Device>();
        string text;
        try { text = File.ReadAllText("/proc/bus/input/devices"); }
        catch { return result; }

        foreach (string block in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string name = "", node = "";
            ulong[] keys = [], rels = [], abs = [], props = [];
            foreach (string raw in block.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("N: Name=", StringComparison.Ordinal)) name = line[8..].Trim('"');
                else if (line.StartsWith("H: Handlers=", StringComparison.Ordinal))
                    node = line[12..].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(h => h.StartsWith("event", StringComparison.Ordinal)) ?? "";
                else if (line.StartsWith("B: KEY=", StringComparison.Ordinal)) keys = Bitmap(line[7..]);
                else if (line.StartsWith("B: REL=", StringComparison.Ordinal)) rels = Bitmap(line[7..]);
                else if (line.StartsWith("B: ABS=", StringComparison.Ordinal)) abs = Bitmap(line[7..]);
                else if (line.StartsWith("B: PROP=", StringComparison.Ordinal)) props = Bitmap(line[8..]);
            }
            if (node.Length == 0) continue;
            bool keyboard = (Has(keys, KEY_A) && Has(keys, KEY_Z)) || Has(keys, KEY_KP0);
            bool mouse = Has(keys, BTN_LEFT) || Has(rels, REL_WHEEL);
            bool touchpad = Has(keys, TapDetector.BTN_TOUCH) && Has(keys, TapDetector.BTN_TOOL_FINGER)
                && Has(abs, TapDetector.ABS_X) && !Has(props, INPUT_PROP_DIRECT);
            if (keyboard || mouse || touchpad)
                result[node] = new Device { Node = node, Name = name, IsKeyboard = keyboard, IsMouse = mouse || touchpad, IsTouchpad = touchpad };
        }
        return result;
    }

    /// <summary>A capability bitmap: hex words, most significant first, each the size of a kernel long.</summary>
    static ulong[] Bitmap(string hex)
    {
        var words = hex.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new ulong[words.Length];
        for (int i = 0; i < words.Length; i++)
            result[words.Length - 1 - i] = Convert.ToUInt64(words[i], 16);
        return result;
    }

    static bool Has(ulong[] bitmap, int bit)
    {
        int word = bit / 64;
        return word < bitmap.Length && (bitmap[word] & (1UL << (bit % 64))) != 0;
    }

    public void Dispose()
    {
        disposed = true;
        thread.Join(1500);
    }
}
