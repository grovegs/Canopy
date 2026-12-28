using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// Copies the texture of a game into a picture the video encoder takes, so the game gets its texture back at once.
internal sealed unsafe class ApplePictureConverter : IDisposable
{
    private readonly nint _session;
    private readonly nint _pool;
    private bool _disposed;

    // Colors have half the resolution, so both sides are even.
    public ApplePictureConverter(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 2);

        var format = CreateNumber(ApplePictureDecoder.VideoRange420);
        var evenWidth = CreateNumber(width & ~1);
        var evenHeight = CreateNumber(height & ~1);
        var surface = CreateDictionary([], []);
        var attributes = CreateDictionary(
            [
                GetConstant(CoreVideo, "kCVPixelBufferPixelFormatTypeKey"),
                GetConstant(CoreVideo, "kCVPixelBufferWidthKey"),
                GetConstant(CoreVideo, "kCVPixelBufferHeightKey"),
                GetConstant(CoreVideo, "kCVPixelBufferIOSurfacePropertiesKey"),
            ],
            [format, evenWidth, evenHeight, surface]);
        nint pool;
        nint session;
        _pool = CVPixelBufferPoolCreate(0, 0, attributes, &pool) == 0 ? pool : 0;
        _session = VTPixelTransferSessionCreate(0, &session) == 0 ? session : 0;
        CFRelease(attributes);
        CFRelease(surface);
        CFRelease(evenHeight);
        CFRelease(evenWidth);
        CFRelease(format);

        if (_session != 0)
        {
            _ = VTSessionSetProperty(_session, GetConstant(VideoToolbox, "kVTPixelTransferPropertyKey_DestinationYCbCrMatrix"), AppleColors.Matrix);
        }
    }

    // Returns a pixel buffer that the caller releases, or zero.
    public nint Convert(nint surface)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        nint source;
        nint target;

        if (_session == 0 || _pool == 0 || CVPixelBufferCreateWithIOSurface(0, surface, 0, &source) != 0)
        {
            return 0;
        }

        if (CVPixelBufferPoolCreatePixelBuffer(0, _pool, &target) != 0)
        {
            CFRelease(source);
            return 0;
        }

        var result = VTPixelTransferSessionTransferImage(_session, source, target);

        CFRelease(source);

        if (result != 0)
        {
            CFRelease(target);
            return 0;
        }

        return target;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_session != 0)
        {
            VTPixelTransferSessionInvalidate(_session);
            CFRelease(_session);
        }

        if (_pool != 0)
        {
            CFRelease(_pool);
        }
    }
}
