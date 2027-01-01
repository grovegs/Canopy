using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Video;

internal static unsafe partial class AndroidMedia
{
    private const string Library = "libmediandk.so";

    public static bool IsSupported { get; } = OperatingSystem.IsAndroid() && NativeLibrary.TryLoad(Library, out _);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint AMediaCodec_createDecoderByType(string kind);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_configure(nint codec, nint format, nint window, nint crypto, uint flags);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_start(nint codec);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_stop(nint codec);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_delete(nint codec);

    [LibraryImport(Library)]
    public static partial nint AMediaCodec_dequeueInputBuffer(nint codec, long microseconds);

    [LibraryImport(Library)]
    public static partial byte* AMediaCodec_getInputBuffer(nint codec, nuint index, nuint* size);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_queueInputBuffer(nint codec, nuint index, nint offset, nuint size, ulong time, uint flags);

    [LibraryImport(Library)]
    public static partial nint AMediaCodec_dequeueOutputBuffer(nint codec, AndroidBufferInfo* info, long microseconds);

    [LibraryImport(Library)]
    public static partial byte* AMediaCodec_getOutputBuffer(nint codec, nuint index, nuint* size);

    [LibraryImport(Library)]
    public static partial int AMediaCodec_releaseOutputBuffer(nint codec, nuint index, [MarshalAs(UnmanagedType.U1)] bool isShown);

    [LibraryImport(Library)]
    public static partial nint AMediaCodec_getOutputFormat(nint codec);

    [LibraryImport(Library)]
    public static partial nint AMediaFormat_new();

    [LibraryImport(Library)]
    public static partial int AMediaFormat_delete(nint format);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial void AMediaFormat_setString(nint format, string name, string value);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial void AMediaFormat_setInt32(nint format, string name, int value);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial void AMediaFormat_setBuffer(nint format, string name, void* data, nuint size);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool AMediaFormat_getBuffer(nint format, string name, void** data, nuint* size);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool AMediaFormat_getInt32(nint format, string name, out int value);
}
