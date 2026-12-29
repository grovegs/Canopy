using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Video;

internal static unsafe class OpenH264
{
    private static readonly Lock s_lock = new();
    private static delegate* unmanaged[Cdecl]<nint*, int> s_createEncoder;
    private static delegate* unmanaged[Cdecl]<nint, void> s_destroyEncoder;
    private static delegate* unmanaged[Cdecl]<nint*, int> s_createDecoder;
    private static delegate* unmanaged[Cdecl]<nint, void> s_destroyDecoder;
    private static volatile bool s_isLoaded;
    private static volatile bool s_isAllowed = true;

    public static bool IsAllowed => s_isAllowed;
    public static bool IsReady => s_isLoaded && s_isAllowed;

    public static void Allow(bool isAllowed)
    {
        s_isAllowed = isAllowed;
    }

    // It stays loaded, because a codec that is still in use would lose its code.
    public static bool TryLoad(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (s_lock)
        {
            if (s_isLoaded)
            {
                return true;
            }

            if (!Environment.Is64BitProcess || !NativeLibrary.TryLoad(path, out var library))
            {
                return false;
            }

            if (!NativeLibrary.TryGetExport(library, "WelsCreateSVCEncoder", out var createEncoder)
                || !NativeLibrary.TryGetExport(library, "WelsDestroySVCEncoder", out var destroyEncoder)
                || !NativeLibrary.TryGetExport(library, "WelsCreateDecoder", out var createDecoder)
                || !NativeLibrary.TryGetExport(library, "WelsDestroyDecoder", out var destroyDecoder))
            {
                NativeLibrary.Free(library);
                return false;
            }

            s_createEncoder = (delegate* unmanaged[Cdecl]<nint*, int>)createEncoder;
            s_destroyEncoder = (delegate* unmanaged[Cdecl]<nint, void>)destroyEncoder;
            s_createDecoder = (delegate* unmanaged[Cdecl]<nint*, int>)createDecoder;
            s_destroyDecoder = (delegate* unmanaged[Cdecl]<nint, void>)destroyDecoder;
            s_isLoaded = true;
            return true;
        }
    }

    public static nint CreateEncoder()
    {
        nint encoder;
        return s_isLoaded && s_createEncoder(&encoder) == 0 ? encoder : 0;
    }

    public static void DestroyEncoder(nint encoder)
    {
        s_destroyEncoder(encoder);
    }

    public static nint CreateDecoder()
    {
        nint decoder;
        return s_isLoaded && s_createDecoder(&decoder) == 0 ? decoder : 0;
    }

    public static void DestroyDecoder(nint decoder)
    {
        s_destroyDecoder(decoder);
    }

    // An object of the library starts with the address of its functions, in the order of codec_api.h.
    public static nint GetFunction(nint instance, int index)
    {
        return (*(nint**)instance)[index];
    }
}
