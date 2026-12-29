using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class ApplePicturePool : IDisposable
{
    private readonly nint _pool;
    private readonly int _width;
    private readonly int _height;
    private bool _disposed;

    public int Width => _width;
    public int Height => _height;

    public ApplePicturePool(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 2);

        _width = width & ~1;
        _height = height & ~1;
        var format = CreateNumber(ApplePictureDecoder.VideoRange420);
        var evenWidth = CreateNumber(_width);
        var evenHeight = CreateNumber(_height);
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
        _pool = CVPixelBufferPoolCreate(0, 0, attributes, &pool) == 0 ? pool : 0;
        CFRelease(attributes);
        CFRelease(surface);
        CFRelease(evenHeight);
        CFRelease(evenWidth);
        CFRelease(format);
    }

    // Returns a pixel buffer that the caller releases, or zero.
    public nint Create()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        nint pixels;
        return _pool != 0 && CVPixelBufferPoolCreatePixelBuffer(0, _pool, &pixels) == 0 ? pixels : 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_pool != 0)
        {
            CFRelease(_pool);
        }
    }
}
