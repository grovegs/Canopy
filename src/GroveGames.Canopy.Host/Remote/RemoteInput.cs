using System.Buffers.Binary;
using System.Text;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Remote;

// What a device does with a game. Not JSON, because it is sent for every move of the pointer.
internal readonly struct RemoteInput
{
    public const int MaxSize = HeaderSize + MaxText;
    private const int HeaderSize = 40;
    private const int MaxText = 32;
    private const int MaxPoints = 16384;
    private const double MaxScale = 8;

    private readonly RemoteInputKind _kind;
    private readonly ulong _tab;
    private readonly GamePointerPhase _phase;
    private readonly GamePointerButton _button;
    private readonly ushort _usage;
    private readonly bool _isPressed;
    private readonly double _x;
    private readonly double _y;
    private readonly double _scale;
    private readonly string? _text;

    public RemoteInputKind Kind => _kind;
    public ulong Tab => _tab;
    public GamePointerPhase Phase => _phase;
    public GamePointerButton Button => _button;
    public ushort Usage => _usage;
    public bool IsPressed => _isPressed;

    // A size for Resize.
    public double X => _x;
    public double Y => _y;
    public double Scale => _scale;
    public string Text => _text ?? string.Empty;

    // Each one says all there is to say, so losing one when the connection is too slow does no harm.
    public bool CanBeSkipped => _kind == RemoteInputKind.Pointer && _phase == GamePointerPhase.Moved;

    private RemoteInput(RemoteInputKind kind, ulong tab, GamePointerPhase phase, GamePointerButton button, ushort usage, bool isPressed, double x, double y, double scale, string? text)
    {
        _kind = kind;
        _tab = tab;
        _phase = phase;
        _button = button;
        _usage = usage;
        _isPressed = isPressed;
        _x = x;
        _y = y;
        _scale = scale;
        _text = text;
    }

    public static RemoteInput Simple(RemoteInputKind kind, ulong tab)
    {
        return new RemoteInput(kind, tab, default, default, 0, false, 0, 0, 0, null);
    }

    public static RemoteInput Resize(ulong tab, int width, int height, double scale)
    {
        return new RemoteInput(RemoteInputKind.Resize, tab, default, default, 0, false, width, height, scale, null);
    }

    public static RemoteInput Pointer(ulong tab, GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        return new RemoteInput(RemoteInputKind.Pointer, tab, phase, button, 0, false, x, y, 0, null);
    }

    public static RemoteInput Scroll(ulong tab, double x, double y)
    {
        return new RemoteInput(RemoteInputKind.Scroll, tab, default, default, 0, false, x, y, 0, null);
    }

    public static RemoteInput Key(ulong tab, ushort usage, string text, bool isPressed)
    {
        return new RemoteInput(RemoteInputKind.Key, tab, default, default, usage, isPressed, 0, 0, 0, text);
    }

    public int Write(Span<byte> target)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, MaxSize);

        target[0] = (byte)RemoteMessageKind.Input;
        target[1] = (byte)_kind;
        target[2] = (byte)_phase;
        target[3] = (byte)_button;
        BinaryPrimitives.WriteUInt16LittleEndian(target[4..], _usage);
        target[6] = _isPressed ? (byte)1 : (byte)0;
        target[7] = 0;
        BinaryPrimitives.WriteUInt64LittleEndian(target[8..], _tab);
        BinaryPrimitives.WriteDoubleLittleEndian(target[16..], _x);
        BinaryPrimitives.WriteDoubleLittleEndian(target[24..], _y);
        BinaryPrimitives.WriteDoubleLittleEndian(target[32..], _scale);
        Encoding.UTF8.TryGetBytes(Text, target.Slice(HeaderSize, MaxText), out var length);
        return HeaderSize + length;
    }

    // Everything is checked here, because an engine gets what comes out of it.
    public static bool TryRead(ReadOnlySpan<byte> source, out RemoteInput input)
    {
        input = default;

        if (source.Length is < HeaderSize or > MaxSize)
        {
            return false;
        }

        var kind = (RemoteInputKind)source[1];
        var phase = (GamePointerPhase)source[2];
        var button = (GamePointerButton)source[3];
        var x = BinaryPrimitives.ReadDoubleLittleEndian(source[16..]);
        var y = BinaryPrimitives.ReadDoubleLittleEndian(source[24..]);
        var scale = BinaryPrimitives.ReadDoubleLittleEndian(source[32..]);

        if (kind > RemoteInputKind.Restart || !Enum.IsDefined(phase) || !Enum.IsDefined(button) || !double.IsFinite(x) || !double.IsFinite(y))
        {
            return false;
        }

        if (kind == RemoteInputKind.Resize && (x is < 1 or > MaxPoints || y is < 1 or > MaxPoints || !(scale is > 0 and <= MaxScale)))
        {
            return false;
        }

        input = new RemoteInput(
            kind,
            BinaryPrimitives.ReadUInt64LittleEndian(source[8..]),
            phase,
            button,
            BinaryPrimitives.ReadUInt16LittleEndian(source[4..]),
            source[6] != 0,
            x,
            y,
            scale,
            source.Length > HeaderSize ? Encoding.UTF8.GetString(source[HeaderSize..]) : null);
        return true;
    }
}
