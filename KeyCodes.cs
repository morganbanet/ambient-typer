using System.Runtime.InteropServices;

namespace AmbientTyper;

/// <summary>
/// A key event: Windows virtual-key code plus the physical (set-1) scan code. The Linux version translates
/// kernel key codes into the same values, so pack lookups and the stereo layout work the same on both.
/// </summary>
readonly record struct KeyInfo(int Vk, int Scan, bool Extended);

/// <summary>
/// Translates keys into the physical key names used by web browsers' KeyboardEvent.code ("KeyA",
/// "ShiftLeft", "ArrowUp", …), which Mechvibes v2 packs use, and translates Mechvibes v1 (iohook) numeric codes into the same names.
/// </summary>
static class KeyCodes
{
    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint uCode, uint uMapType);
    const uint MAPVK_VK_TO_VSC_EX = 4;

    /// <summary>Physical key name for a key event from the hook, or null if unknown.</summary>
    public static string? FromKey(KeyInfo k)
    {
        // A few keys share scan codes and are easier to tell apart by virtual key.
        switch (k.Vk)
        {
            case 0x13: return "Pause";
            case 0x90: return "NumLock";
            case 0x2C: return "PrintScreen";
        }

        int scan = k.Scan;
        bool ext = k.Extended;
        if (scan == 0 && OperatingSystem.IsWindows())
        {
            // Some injected input has no scan code: derive it from the virtual key.
            uint s = MapVirtualKey((uint)k.Vk, MAPVK_VK_TO_VSC_EX);
            scan = (int)(s & 0xFF);
            ext = (s & 0xFF00) is 0xE000 or 0xE100;
        }
        return WindowsScan.TryGetValue(scan | (ext ? 0x100 : 0), out var name) ? name : null;
    }

    /// <summary>Physical key name for a Mechvibes v1 (iohook) keycode, or null if unknown.</summary>
    public static string? FromIohook(int code) => Iohook.TryGetValue(code, out var name) ? name : null;

    // ----- Windows set-1 scan codes (0x100 = extended / E0-prefixed) -----
    static readonly Dictionary<int, string> WindowsScan = BuildWindows();

    static Dictionary<int, string> BuildWindows()
    {
        var d = new Dictionary<int, string>();
        void Seq(int start, params string[] names) { for (int i = 0; i < names.Length; i++) d[start + i] = names[i]; }

        d[0x01] = "Escape";
        Seq(0x02, "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0", "Minus", "Equal", "Backspace", "Tab");
        Seq(0x10, "KeyQ", "KeyW", "KeyE", "KeyR", "KeyT", "KeyY", "KeyU", "KeyI", "KeyO", "KeyP", "BracketLeft", "BracketRight", "Enter", "ControlLeft");
        Seq(0x1E, "KeyA", "KeyS", "KeyD", "KeyF", "KeyG", "KeyH", "KeyJ", "KeyK", "KeyL", "Semicolon", "Quote", "Backquote", "ShiftLeft", "Backslash");
        Seq(0x2C, "KeyZ", "KeyX", "KeyC", "KeyV", "KeyB", "KeyN", "KeyM", "Comma", "Period", "Slash", "ShiftRight", "NumpadMultiply", "AltLeft", "Space", "CapsLock");
        Seq(0x3B, "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "NumLock", "ScrollLock");
        Seq(0x47, "Numpad7", "Numpad8", "Numpad9", "NumpadSubtract", "Numpad4", "Numpad5", "Numpad6", "NumpadAdd", "Numpad1", "Numpad2", "Numpad3", "Numpad0", "NumpadDecimal");
        d[0x56] = "IntlBackslash"; d[0x57] = "F11"; d[0x58] = "F12";
        Seq(0x64, "F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23");
        d[0x76] = "F24";

        const int E = 0x100;
        d[E | 0x1C] = "NumpadEnter"; d[E | 0x1D] = "ControlRight"; d[E | 0x35] = "NumpadDivide"; d[E | 0x36] = "ShiftRight";
        d[E | 0x37] = "PrintScreen"; d[E | 0x38] = "AltRight"; d[E | 0x45] = "NumLock";
        d[E | 0x47] = "Home"; d[E | 0x48] = "ArrowUp"; d[E | 0x49] = "PageUp"; d[E | 0x4B] = "ArrowLeft"; d[E | 0x4D] = "ArrowRight";
        d[E | 0x4F] = "End"; d[E | 0x50] = "ArrowDown"; d[E | 0x51] = "PageDown"; d[E | 0x52] = "Insert"; d[E | 0x53] = "Delete";
        d[E | 0x5B] = "MetaLeft"; d[E | 0x5C] = "MetaRight"; d[E | 0x5D] = "ContextMenu";
        return d;
    }

    // ----- Mechvibes v1 / iohook keycodes, matching Mechvibes' own v1→v2 converter -----
    static readonly Dictionary<int, string> Iohook = BuildIohook();

    static Dictionary<int, string> BuildIohook()
    {
        var d = new Dictionary<int, string>();
        void Seq(int start, params string[] names) { for (int i = 0; i < names.Length; i++) d[start + i] = names[i]; }

        // Plain codes are the same as Windows scan codes.
        foreach (var (key, name) in WindowsScan)
            if (key <= 0x58) d[key] = name;
        d[69] = "NumLock";
        Seq(91, "F13", "F14", "F15"); Seq(99, "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24");
        d[94] = "IntlBackslash"; d[96] = "Clear";
        d[112] = "Convert"; d[115] = "Lang1"; d[119] = "Lang2"; d[121] = "KanaMode"; d[123] = "HiraganaKatakana"; d[125] = "IntlYen"; d[126] = "NumpadComma";

        // 0x0Exx extended codes (what most v1 packs use)
        d[3597] = "NumpadEqual"; d[3612] = "NumpadEnter"; d[3613] = "ControlRight"; d[3637] = "NumpadDivide"; d[3639] = "PrintScreen";
        d[3640] = "AltRight"; d[3653] = "Pause"; d[3655] = "Home"; d[3657] = "PageUp"; d[3663] = "End"; d[3665] = "PageDown";
        d[3666] = "Insert"; d[3667] = "Delete"; d[3675] = "MetaLeft"; d[3676] = "MetaRight"; d[3677] = "ContextMenu";

        // 0xE0xx codes
        d[57399] = "PrintScreen"; d[58437] = "Pause"; d[57415] = "Home"; d[57416] = "ArrowUp"; d[57417] = "PageUp"; d[57419] = "ArrowLeft";
        d[57421] = "ArrowRight"; d[57423] = "End"; d[57424] = "ArrowDown"; d[57425] = "PageDown"; d[57426] = "Insert"; d[57427] = "Delete";
        d[57400] = "AltRight"; d[57435] = "MetaLeft"; d[57436] = "MetaRight"; d[57437] = "ContextMenu";
        d[58444] = "Clear"; d[58470] = "IntlBackslash";

        // numpad keys with Num Lock off
        d[60999] = "Home"; d[61000] = "ArrowUp"; d[61001] = "PageUp"; d[61003] = "ArrowLeft"; d[61004] = "Clear"; d[61005] = "ArrowRight";
        d[61007] = "End"; d[61008] = "ArrowDown"; d[61009] = "PageDown"; d[61010] = "Insert"; d[61011] = "Delete";
        return d;
    }
}
