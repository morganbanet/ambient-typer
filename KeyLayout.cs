namespace AmbientTyper;

enum KeyKind { Key, Space, Enter, Backspace }

/// <summary>Maps virtual-key codes to a sound category and a stereo position on a typical US layout.</summary>
static class KeyLayout
{
    const double KeyboardWidth = 14.5; // in key units, main block only
    const double Spread = 0.55;         // max pan for the outermost keys
    static readonly Dictionary<int, double> x = Build();

    public static KeyKind Classify(int vk) => vk switch
    {
        0x20 => KeyKind.Space,
        0x0D => KeyKind.Enter,
        0x08 or 0x2E => KeyKind.Backspace, // Backspace, Delete
        _ => KeyKind.Key,
    };

    public static float Pan(int vk)
    {
        if (!x.TryGetValue(vk, out double pos)) return 0f;
        double pan = (pos / KeyboardWidth - 0.5) * 2 * Spread;
        return (float)Math.Clamp(pan, -0.7, 0.7);
    }

    static Dictionary<int, double> Build()
    {
        var d = new Dictionary<int, double>();
        void Row(double start, params int[] vks) { for (int i = 0; i < vks.Length; i++) d[vks[i]] = start + i; }
        static int[] Chars(string s) => s.Select(c => (int)c).ToArray();

        // Number row: ` 1..0 - =  then Backspace
        Row(0.5, 0xC0); Row(1.5, Chars("1234567890")); Row(11.5, 0xBD, 0xBB); d[0x08] = 13.8;
        // Top row
        d[0x09] = 0.6; Row(2.0, Chars("QWERTYUIOP")); Row(12.0, 0xDB, 0xDD, 0xDC);
        // Home row
        d[0x14] = 0.8; Row(2.25, Chars("ASDFGHJKL")); Row(11.25, 0xBA, 0xDE); d[0x0D] = 13.6;
        // Bottom row
        d[0xA0] = 1.1; Row(2.75, Chars("ZXCVBNM")); Row(9.75, 0xBC, 0xBE, 0xBF); d[0xA1] = 13.4;
        // Space bar row
        d[0xA2] = 0.6; d[0x5B] = 1.8; d[0xA4] = 3.0; d[0x20] = 7.0; d[0xA5] = 10.8; d[0x5C] = 12.0; d[0xA3] = 13.9;
        // Escape + function keys
        d[0x1B] = 0.5; for (int i = 0; i < 12; i++) d[0x70 + i] = 2.0 + i * 0.98;
        // Navigation cluster, arrows and numpad sit to the right of the main block
        foreach (int vk in new[] { 0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x91, 0x13 }) d[vk] = 15.8;
        for (int vk = 0x60; vk <= 0x6F; vk++) d[vk] = 18.0;
        d[0x90] = 18.0;
        return d;
    }
}
