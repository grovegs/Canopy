using Avalonia.Input;

namespace GroveGames.Canopy.Desktop.Games;

// USB HID keyboard usages (HID Usage Tables, page 0x07).
internal static class KeyUsage
{
    public static ushort Get(PhysicalKey key)
    {
        return key switch
        {
            >= PhysicalKey.A and <= PhysicalKey.Z => (ushort)(0x04 + (key - PhysicalKey.A)),
            >= PhysicalKey.Digit1 and <= PhysicalKey.Digit9 => (ushort)(0x1E + (key - PhysicalKey.Digit1)),
            >= PhysicalKey.F1 and <= PhysicalKey.F12 => (ushort)(0x3A + (key - PhysicalKey.F1)),
            PhysicalKey.Digit0 => 0x27,
            PhysicalKey.Enter => 0x28,
            PhysicalKey.Escape => 0x29,
            PhysicalKey.Backspace => 0x2A,
            PhysicalKey.Tab => 0x2B,
            PhysicalKey.Space => 0x2C,
            PhysicalKey.Minus => 0x2D,
            PhysicalKey.Equal => 0x2E,
            PhysicalKey.BracketLeft => 0x2F,
            PhysicalKey.BracketRight => 0x30,
            PhysicalKey.Backslash => 0x31,
            PhysicalKey.Semicolon => 0x33,
            PhysicalKey.Quote => 0x34,
            PhysicalKey.Backquote => 0x35,
            PhysicalKey.Comma => 0x36,
            PhysicalKey.Period => 0x37,
            PhysicalKey.Slash => 0x38,
            PhysicalKey.Home => 0x4A,
            PhysicalKey.PageUp => 0x4B,
            PhysicalKey.Delete => 0x4C,
            PhysicalKey.End => 0x4D,
            PhysicalKey.PageDown => 0x4E,
            PhysicalKey.ArrowRight => 0x4F,
            PhysicalKey.ArrowLeft => 0x50,
            PhysicalKey.ArrowDown => 0x51,
            PhysicalKey.ArrowUp => 0x52,
            PhysicalKey.ControlLeft => 0xE0,
            PhysicalKey.ShiftLeft => 0xE1,
            PhysicalKey.AltLeft => 0xE2,
            PhysicalKey.ControlRight => 0xE4,
            PhysicalKey.ShiftRight => 0xE5,
            PhysicalKey.AltRight => 0xE6,
            _ => 0,
        };
    }
}
