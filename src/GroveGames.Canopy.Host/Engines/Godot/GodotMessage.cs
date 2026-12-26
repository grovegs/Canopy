using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace GroveGames.Canopy.Host.Engines.Godot;

// A message of Godot's debugger: its length, then a list of a name, a thread and the values. Each value starts with its kind, all little-endian.
internal readonly ref struct GodotMessage
{
    public const int HeaderSize = 4;

    private const int WordSize = 4;
    private const int KindMask = 0xFF;
    private const int LongFlag = 1 << 16;
    private const int MainThread = 1;

    private readonly ReadOnlySpan<byte> _name;
    private readonly ReadOnlySpan<byte> _data;

    public ReadOnlySpan<byte> Name => _name;

    // The bytes of the first value, when it has bytes.
    public ReadOnlySpan<byte> Data => _data;

    private GodotMessage(ReadOnlySpan<byte> name, ReadOnlySpan<byte> data)
    {
        _name = name;
        _data = data;
    }

    // Takes a message without its length. One that makes no sense has no name.
    public static GodotMessage Parse(ReadOnlySpan<byte> content)
    {
        if (!TryReadWord(ref content, out var kind) || (kind & KindMask) != (int)GodotValueKind.List || !TryReadWord(ref content, out _)
            || !TryReadWord(ref content, out kind) || (kind & KindMask) != (int)GodotValueKind.Text || !TryReadBytes(ref content, out var name)
            || !TryReadWord(ref content, out kind) || (kind & KindMask) != (int)GodotValueKind.Integer || !TrySkip(ref content, (kind & LongFlag) != 0 ? WordSize * 2 : WordSize))
        {
            return default;
        }

        return TryReadWord(ref content, out kind) && (kind & KindMask) == (int)GodotValueKind.List && TryReadWord(ref content, out _)
            && TryReadWord(ref content, out kind) && (kind & KindMask) == (int)GodotValueKind.Data && TryReadBytes(ref content, out var data)
            ? new GodotMessage(name, data)
            : new GodotMessage(name, default);
    }

    // A number becomes the first value.
    public static void Write(IBufferWriter<byte> writer, string name, int? number, params ReadOnlySpan<GodotValue> values)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var nameLength = Encoding.UTF8.GetByteCount(name);
        var length = WordSize * (number is null ? 8 : 10) + Align(nameLength);

        foreach (var value in values)
        {
            length += WordSize * 2 + value.Kind switch
            {
                GodotValueKind.Size => WordSize,
                GodotValueKind.Data => Align(value.Bytes.Length),
                _ => 0,
            };
        }

        var span = writer.GetSpan(HeaderSize + length)[..(HeaderSize + length)];
        span.Clear();
        WriteWords(ref span, length, (int)GodotValueKind.List, 3, (int)GodotValueKind.Text, nameLength);
        Encoding.UTF8.GetBytes(name, span);
        span = span[Align(nameLength)..];
        WriteWords(ref span, (int)GodotValueKind.Integer, MainThread, (int)GodotValueKind.List, values.Length + (number is null ? 0 : 1));

        if (number is { } first)
        {
            WriteWords(ref span, (int)GodotValueKind.Integer, first);
        }

        foreach (var value in values)
        {
            switch (value.Kind)
            {
                case GodotValueKind.Size:
                    WriteWords(ref span, (int)value.Kind, value.X, value.Y);
                    break;
                case GodotValueKind.Data:
                    WriteWords(ref span, (int)value.Kind, value.Bytes.Length);
                    value.Bytes.CopyTo(span);
                    span = span[Align(value.Bytes.Length)..];
                    break;
                default:
                    WriteWords(ref span, (int)value.Kind, value.X);
                    break;
            }
        }

        writer.Advance(HeaderSize + length);
    }

    private static int Align(int length)
    {
        return (length + WordSize - 1) & ~(WordSize - 1);
    }

    private static void WriteWords(ref Span<byte> span, params ReadOnlySpan<int> words)
    {
        foreach (var word in words)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span, word);
            span = span[WordSize..];
        }
    }

    private static bool TryReadWord(scoped ref ReadOnlySpan<byte> content, out int word)
    {
        if (!BinaryPrimitives.TryReadInt32LittleEndian(content, out word))
        {
            return false;
        }

        content = content[WordSize..];
        return true;
    }

    private static bool TryReadBytes(scoped ref ReadOnlySpan<byte> content, out ReadOnlySpan<byte> bytes)
    {
        bytes = default;

        if (!TryReadWord(ref content, out var length) || length < 0 || length > content.Length)
        {
            return false;
        }

        bytes = content[..length];
        return TrySkip(ref content, Math.Min(Align(length), content.Length));
    }

    private static bool TrySkip(scoped ref ReadOnlySpan<byte> content, int length)
    {
        if (length > content.Length)
        {
            return false;
        }

        content = content[length..];
        return true;
    }
}
