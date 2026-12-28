using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GroveGames.Canopy.Host.Remote;

internal static class RemoteMessage
{
    public const int FrameHeaderSize = 1 + sizeof(ulong);
    public const int FileHeaderSize = 1 + sizeof(int);

    public static byte[] Create<T>(RemoteMessageKind kind, T content, JsonTypeInfo<T> type)
    {
        using var stream = new MemoryStream();
        stream.WriteByte((byte)kind);
        JsonSerializer.Serialize(stream, content, type);
        return stream.ToArray();
    }

    // Throws JsonException when it is not what it says it is.
    public static T Read<T>(ReadOnlySpan<byte> message, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(message[1..], type) ?? throw new JsonException();
        }
        catch (ArgumentException exception)
        {
            throw new JsonException(exception.Message, exception);
        }
    }

    public static void WriteFrameHeader(Span<byte> target, RemoteMessageKind kind, ulong tab)
    {
        target[0] = (byte)kind;
        BinaryPrimitives.WriteUInt64LittleEndian(target[1..], tab);
    }

    public static void WriteFileHeader(Span<byte> target, int file)
    {
        target[0] = (byte)RemoteMessageKind.File;
        BinaryPrimitives.WriteInt32LittleEndian(target[1..], file);
    }

    public static int ReadFile(ReadOnlySpan<byte> message)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(message[1..]);
    }

    public static ulong ReadFrameTab(ReadOnlySpan<byte> message)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(message[1..]);
    }
}
