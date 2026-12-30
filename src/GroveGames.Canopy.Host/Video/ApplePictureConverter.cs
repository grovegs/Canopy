using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class ApplePictureConverter : IDisposable
{
    private readonly nint _session;
    private readonly ApplePicturePool _pictures;
    private bool _disposed;

    public ApplePictureConverter(int width, int height)
    {
        _pictures = new ApplePicturePool(width, height);
        nint session;
        _session = VTPixelTransferSessionCreate(0, &session) == 0 ? session : 0;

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

        if (_session == 0 || CVPixelBufferCreateWithIOSurface(0, surface, 0, &source) != 0)
        {
            return 0;
        }

        var target = _pictures.Create();

        if (target == 0)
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

        _pictures.Dispose();
    }
}
