namespace GroveGames.Canopy.Host.Engines.Godot;

// The few kinds of Variant that Canopy sends.
internal readonly struct GodotValue
{
    private readonly GodotValueKind _kind;
    private readonly int _x;
    private readonly int _y;
    private readonly byte[]? _bytes;

    public GodotValueKind Kind => _kind;
    public int X => _x;
    public int Y => _y;
    public byte[] Bytes => _bytes ?? [];

    private GodotValue(GodotValueKind kind, int x, int y, byte[]? bytes)
    {
        _kind = kind;
        _x = x;
        _y = y;
        _bytes = bytes;
    }

    public static GodotValue Boolean(bool value)
    {
        return new GodotValue(GodotValueKind.Boolean, value ? 1 : 0, 0, null);
    }

    public static GodotValue Integer(int value)
    {
        return new GodotValue(GodotValueKind.Integer, value, 0, null);
    }

    public static GodotValue Number(double value)
    {
        return new GodotValue(GodotValueKind.Number, BitConverter.SingleToInt32Bits((float)value), 0, null);
    }

    public static GodotValue Size(int width, int height)
    {
        return new GodotValue(GodotValueKind.Size, width, height, null);
    }

    public static GodotValue Data(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return new GodotValue(GodotValueKind.Data, 0, 0, bytes);
    }
}
