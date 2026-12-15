namespace AmbientTyper;

/// <summary>
/// Translates Linux kernel key codes (KEY_* from linux/input-event-codes.h) into the Windows virtual-key and
/// set-1 scan codes the shared pack code works with. The kernel's codes 1-88 are the set-1 scan codes already;
/// the rest are mapped by hand. Unknown keys still make the regular key sound.
/// </summary>
static class EvdevKeys
{
    static readonly Dictionary<int, KeyInfo> map = Build();

    public static KeyInfo ToKeyInfo(int code) => map.TryGetValue(code, out var k) ? k : new KeyInfo(0, 0, false);

    static Dictionary<int, KeyInfo> Build()
    {
        var d = new Dictionary<int, KeyInfo>();
        void K(int code, int vk, int scan = -1, bool ext = false) => d[code] = new KeyInfo(vk, scan < 0 ? code : scan, ext);
        void Seq(int startCode, params int[] vks) { for (int i = 0; i < vks.Length; i++) K(startCode + i, vks[i]); }
        static int[] Chars(string s) => s.Select(c => (int)c).ToArray();

        K(1, 0x1B);                                               // Esc
        Seq(2, Chars("1234567890"));                              // 1..0
        Seq(12, 0xBD, 0xBB, 0x08, 0x09);                          // - = Backspace Tab
        Seq(16, Chars("QWERTYUIOP"));
        Seq(26, 0xDB, 0xDD, 0x0D, 0xA2);                          // [ ] Enter LeftCtrl
        Seq(30, Chars("ASDFGHJKL"));
        Seq(39, 0xBA, 0xDE, 0xC0, 0xA0, 0xDC);                    // ; ' ` LeftShift \
        Seq(44, Chars("ZXCVBNM"));
        Seq(51, 0xBC, 0xBE, 0xBF, 0xA1, 0x6A, 0xA4, 0x20, 0x14);  // , . / RightShift Numpad* LeftAlt Space CapsLock
        for (int i = 0; i < 10; i++) K(59 + i, 0x70 + i);         // F1..F10
        K(69, 0x90); K(70, 0x91);                                 // NumLock ScrollLock
        Seq(71, 0x67, 0x68, 0x69, 0x6D, 0x64, 0x65, 0x66, 0x6B, 0x61, 0x62, 0x63, 0x60, 0x6E); // numpad
        K(86, 0xE2); K(87, 0x7A); K(88, 0x7B);                    // IntlBackslash F11 F12

        // Keys Windows reports with an E0 (extended) prefix.
        K(96, 0x0D, 0x1C, true);   // Numpad Enter
        K(97, 0xA3, 0x1D, true);   // Right Ctrl
        K(98, 0x6F, 0x35, true);   // Numpad /
        K(99, 0x2C, 0x37, true);   // Print Screen
        K(100, 0xA5, 0x38, true);  // Right Alt
        K(102, 0x24, 0x47, true);  // Home
        K(103, 0x26, 0x48, true);  // Up
        K(104, 0x21, 0x49, true);  // Page Up
        K(105, 0x25, 0x4B, true);  // Left
        K(106, 0x27, 0x4D, true);  // Right
        K(107, 0x23, 0x4F, true);  // End
        K(108, 0x28, 0x50, true);  // Down
        K(109, 0x22, 0x51, true);  // Page Down
        K(110, 0x2D, 0x52, true);  // Insert
        K(111, 0x2E, 0x53, true);  // Delete
        K(119, 0x13, 0x45);        // Pause
        K(125, 0x5B, 0x5B, true);  // Left Super
        K(126, 0x5C, 0x5C, true);  // Right Super
        K(127, 0x5D, 0x5D, true);  // Menu

        // F13..F24
        for (int i = 0; i < 11; i++) K(183 + i, 0x7C + i, 0x64 + i);
        K(194, 0x87, 0x76);
        return d;
    }
}
