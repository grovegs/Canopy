namespace GroveGames.Canopy.Host.Engines.Godot;

// The numbers of Godot's Key for a key on the keyboard. Checked with OS.get_keycode_string in Godot 4.8.
internal static class GodotKey
{
    private const int Special = 1 << 22;

    // Zero for a key Godot does not know.
    public static int GetPlace(ushort usage)
    {
        return usage switch
        {
            >= 0x04 and <= 0x1D => 'A' + usage - 0x04,
            >= 0x1E and <= 0x26 => '1' + usage - 0x1E,
            0x27 => '0',
            0x28 => Special | 0x05,
            0x29 => Special | 0x01,
            0x2A => Special | 0x04,
            0x2B => Special | 0x02,
            0x2C => ' ',
            0x2D => '-',
            0x2E => '=',
            0x2F => '[',
            0x30 => ']',
            0x31 => '\\',
            0x33 => ';',
            0x34 => '\'',
            0x35 => '`',
            0x36 => ',',
            0x37 => '.',
            0x38 => '/',
            0x39 => Special | 0x19,
            >= 0x3A and <= 0x45 => Special | (0x1C + usage - 0x3A),
            0x46 => Special | 0x0A,
            0x47 => Special | 0x1B,
            0x48 => Special | 0x09,
            0x49 => Special | 0x07,
            0x4A => Special | 0x0D,
            0x4B => Special | 0x13,
            0x4C => Special | 0x08,
            0x4D => Special | 0x0E,
            0x4E => Special | 0x14,
            0x4F => Special | 0x11,
            0x50 => Special | 0x0F,
            0x51 => Special | 0x12,
            0x52 => Special | 0x10,
            0x53 => Special | 0x1A,
            0x54 => Special | 0x82,
            0x55 => Special | 0x81,
            0x56 => Special | 0x83,
            0x57 => Special | 0x85,
            0x58 => Special | 0x06,
            >= 0x59 and <= 0x61 => Special | (0x87 + usage - 0x59),
            0x62 => Special | 0x86,
            0x63 => Special | 0x84,
            0xE0 or 0xE4 => Special | 0x16,
            0xE1 or 0xE5 => Special | 0x15,
            0xE2 or 0xE6 => Special | 0x18,
            0xE3 or 0xE7 => Special | 0x17,
            _ => 0,
        };
    }

    // What the user's layout has at that place, for a key that types one letter or sign.
    public static int GetKey(int place, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return place < Special && text.Length == 1 && text[0] > ' ' && text[0] != 0x7F ? char.ToUpperInvariant(text[0]) : place;
    }
}
