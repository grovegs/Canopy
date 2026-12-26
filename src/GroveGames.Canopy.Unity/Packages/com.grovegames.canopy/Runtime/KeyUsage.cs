using UnityEngine.InputSystem;

namespace GroveGames.Canopy.Unity
{
    // USB HID keyboard usages (HID Usage Tables, page 0x07).
    internal static class KeyUsage
    {
        public static Key GetKey(uint usage)
        {
            return usage switch
            {
                >= 0x04 and <= 0x1D => Key.A + (int)(usage - 0x04),
                >= 0x1E and <= 0x27 => Key.Digit1 + (int)(usage - 0x1E),
                >= 0x3A and <= 0x45 => Key.F1 + (int)(usage - 0x3A),
                0x28 => Key.Enter,
                0x29 => Key.Escape,
                0x2A => Key.Backspace,
                0x2B => Key.Tab,
                0x2C => Key.Space,
                0x2D => Key.Minus,
                0x2E => Key.Equals,
                0x2F => Key.LeftBracket,
                0x30 => Key.RightBracket,
                0x31 => Key.Backslash,
                0x33 => Key.Semicolon,
                0x34 => Key.Quote,
                0x35 => Key.Backquote,
                0x36 => Key.Comma,
                0x37 => Key.Period,
                0x38 => Key.Slash,
                0x4A => Key.Home,
                0x4B => Key.PageUp,
                0x4C => Key.Delete,
                0x4D => Key.End,
                0x4E => Key.PageDown,
                0x4F => Key.RightArrow,
                0x50 => Key.LeftArrow,
                0x51 => Key.DownArrow,
                0x52 => Key.UpArrow,
                0xE0 => Key.LeftCtrl,
                0xE1 => Key.LeftShift,
                0xE2 => Key.LeftAlt,
                0xE4 => Key.RightCtrl,
                0xE5 => Key.RightShift,
                0xE6 => Key.RightAlt,
                _ => Key.None,
            };
        }
    }
}
