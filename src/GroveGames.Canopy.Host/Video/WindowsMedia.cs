using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Video;

// The numbers are the places of the functions in the interfaces of Media Foundation, from mfobjects.h, mftransform.h and strmif.h.
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsMedia
{
    public const uint Hardware = 0x4 | 0x40;
    public const uint Software = 0x1 | 0x40;
    public const int NeedMoreInput = unchecked((int)0xC00D6D72);
    public const int StreamChanged = unchecked((int)0xC00D6D61);

    private const string Library = "mfplat.dll";
    private const uint Version = 0x20070;
    private const uint WithoutNetwork = 1;
    private const int ReleaseFunction = 2;
    private const int QueryFunction = 0;
    private const int SetNumberFunction = 21;
    private const int SetLongFunction = 22;
    private const int SetGuidFunction = 24;
    private const int ActivateFunction = 33;
    private const ushort NumberKind = 19;
    private const ushort BooleanKind = 11;
    private static readonly Guid s_encoders = new(0xf79eac7d, 0xe545, 0x4387, 0xbd, 0xee, 0xd6, 0x47, 0xd7, 0xbd, 0xe4, 0x2a);
    private static readonly Guid s_transform = new(0xbf94c121, 0x5b05, 0x4e6f, 0x80, 0x00, 0xba, 0x59, 0x89, 0x61, 0x41, 0x4d);
    private static readonly Lazy<bool> s_isStarted = new(Start);
    private static readonly Lazy<bool> s_hasEncoder = new(FindEncoder);

    public static readonly Guid VideoData = new(0x73646976, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
    public static readonly Guid H264 = new(0x34363248, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);
    public static readonly Guid Nv12 = new(0x3231564E, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71);

    public static bool IsStarted => s_isStarted.Value;
    public static bool HasEncoder => s_hasEncoder.Value;

    public static nint[] CreateEncoders(uint kind)
    {
        if (!IsStarted)
        {
            return [];
        }

        var input = new MediaKind(VideoData, Nv12);
        var output = new MediaKind(VideoData, H264);

        if (MFTEnumEx(s_encoders, kind, &input, &output, out var found, out var count) < 0)
        {
            return [];
        }

        var encoders = new List<nint>();

        for (var i = 0; i < count; i++)
        {
            fixed (Guid* id = &s_transform)
            {
                nint encoder;

                if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)GetFunction(found[i], ActivateFunction))(found[i], id, &encoder) >= 0)
                {
                    encoders.Add(encoder);
                }
            }

            Release(found[i]);
        }

        Marshal.FreeCoTaskMem((nint)found);
        return [.. encoders];
    }

    public static nint GetFunction(nint instance, int index)
    {
        return (*(nint**)instance)[index];
    }

    public static nint Query(nint instance, in Guid id)
    {
        nint result;

        fixed (Guid* pointer = &id)
        {
            return ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)GetFunction(instance, QueryFunction))(instance, pointer, &result) >= 0 ? result : 0;
        }
    }

    public static void Release(nint instance)
    {
        if (instance != 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)GetFunction(instance, ReleaseFunction))(instance);
        }
    }

    public static void Set(nint attributes, in Guid key, int value)
    {
        fixed (Guid* pointer = &key)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, Guid*, int, int>)GetFunction(attributes, SetNumberFunction))(attributes, pointer, value);
        }
    }

    public static void Set(nint attributes, in Guid key, int first, int second)
    {
        fixed (Guid* pointer = &key)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, Guid*, long, int>)GetFunction(attributes, SetLongFunction))(attributes, pointer, ((long)first << 32) | (uint)second);
        }
    }

    public static void Set(nint attributes, in Guid key, in Guid value)
    {
        fixed (Guid* pointer = &key, content = &value)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)GetFunction(attributes, SetGuidFunction))(attributes, pointer, content);
        }
    }

    public static void SetOption(nint codec, in Guid key, int value, bool isBoolean = false)
    {
        const int SetFunction = 9;

        if (codec == 0)
        {
            return;
        }

        var variant = stackalloc long[3];
        *(ushort*)variant = isBoolean ? BooleanKind : NumberKind;
        variant[1] = isBoolean ? (value != 0 ? 0xFFFF : 0) : (uint)value;

        fixed (Guid* pointer = &key)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, Guid*, long*, int>)GetFunction(codec, SetFunction))(codec, pointer, variant);
        }
    }

    private static bool Start()
    {
        return NativeLibrary.TryLoad(Library, out _) && MFStartup(Version, WithoutNetwork) >= 0;
    }

    private static bool FindEncoder()
    {
        var encoders = CreateEncoders(Hardware);

        foreach (var encoder in encoders)
        {
            Release(encoder);
        }

        return encoders.Length > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MediaKind
    {
        public Guid Major;
        public Guid Minor;

        public MediaKind(Guid major, Guid minor)
        {
            Major = major;
            Minor = minor;
        }
    }

    [LibraryImport(Library)]
    private static partial int MFStartup(uint version, uint flags);

    [LibraryImport(Library)]
    private static partial int MFTEnumEx(Guid category, uint flags, MediaKind* input, MediaKind* output, out nint* found, out uint count);

    [LibraryImport(Library)]
    public static partial int MFCreateMediaType(out nint type);

    [LibraryImport(Library)]
    public static partial int MFCreateSample(out nint sample);

    [LibraryImport(Library)]
    public static partial int MFCreateMemoryBuffer(int length, out nint buffer);
}
