namespace GroveGames.Canopy.Host.Engines.Html;

// How a page knows a key: its place on the keyboard, its name, and the old numeric code.
internal readonly struct HtmlKey
{
    private static readonly string[] s_letters = [.. Enumerable.Range('A', 26).Select(static letter => "Key" + (char)letter)];
    private static readonly string[] s_digits = [.. Enumerable.Range(1, 9).Select(static digit => "Digit" + digit)];
    private static readonly string[] s_functions = [.. Enumerable.Range(1, 12).Select(static number => "F" + number)];

    private readonly string _code;
    private readonly string _name;
    private readonly int _number;

    public string Code => _code ?? string.Empty;

    // Empty for a key that types something, because that depends on the layout.
    public string Name => _name ?? string.Empty;
    public int Number => _number;

    private HtmlKey(string code, string name, int number)
    {
        _code = code;
        _name = name;
        _number = number;
    }

    public static HtmlKey Get(ushort usage)
    {
        return usage switch
        {
            >= 0x04 and <= 0x1D => new HtmlKey(s_letters[usage - 0x04], string.Empty, 'A' + usage - 0x04),
            >= 0x1E and <= 0x26 => new HtmlKey(s_digits[usage - 0x1E], string.Empty, '1' + usage - 0x1E),
            0x27 => new HtmlKey("Digit0", string.Empty, '0'),
            0x28 => new HtmlKey("Enter", "Enter", 13),
            0x29 => new HtmlKey("Escape", "Escape", 27),
            0x2A => new HtmlKey("Backspace", "Backspace", 8),
            0x2B => new HtmlKey("Tab", "Tab", 9),
            0x2C => new HtmlKey("Space", " ", 32),
            0x2D => new HtmlKey("Minus", string.Empty, 189),
            0x2E => new HtmlKey("Equal", string.Empty, 187),
            0x2F => new HtmlKey("BracketLeft", string.Empty, 219),
            0x30 => new HtmlKey("BracketRight", string.Empty, 221),
            0x31 => new HtmlKey("Backslash", string.Empty, 220),
            0x33 => new HtmlKey("Semicolon", string.Empty, 186),
            0x34 => new HtmlKey("Quote", string.Empty, 222),
            0x35 => new HtmlKey("Backquote", string.Empty, 192),
            0x36 => new HtmlKey("Comma", string.Empty, 188),
            0x37 => new HtmlKey("Period", string.Empty, 190),
            0x38 => new HtmlKey("Slash", string.Empty, 191),
            >= 0x3A and <= 0x45 => new HtmlKey(s_functions[usage - 0x3A], s_functions[usage - 0x3A], 112 + usage - 0x3A),
            0x4A => new HtmlKey("Home", "Home", 36),
            0x4B => new HtmlKey("PageUp", "PageUp", 33),
            0x4C => new HtmlKey("Delete", "Delete", 46),
            0x4D => new HtmlKey("End", "End", 35),
            0x4E => new HtmlKey("PageDown", "PageDown", 34),
            0x4F => new HtmlKey("ArrowRight", "ArrowRight", 39),
            0x50 => new HtmlKey("ArrowLeft", "ArrowLeft", 37),
            0x51 => new HtmlKey("ArrowDown", "ArrowDown", 40),
            0x52 => new HtmlKey("ArrowUp", "ArrowUp", 38),
            0xE0 => new HtmlKey("ControlLeft", "Control", 17),
            0xE1 => new HtmlKey("ShiftLeft", "Shift", 16),
            0xE2 => new HtmlKey("AltLeft", "Alt", 18),
            0xE4 => new HtmlKey("ControlRight", "Control", 17),
            0xE5 => new HtmlKey("ShiftRight", "Shift", 16),
            0xE6 => new HtmlKey("AltRight", "Alt", 18),
            _ => default,
        };
    }
}
