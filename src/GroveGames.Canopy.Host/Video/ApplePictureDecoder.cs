using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// Turns compressed pictures of one format into pixels with the media hardware.
internal sealed unsafe class ApplePictureDecoder : IDisposable
{
    public const int Bgra = 0x42475241;
    public const int VideoRange420 = 0x34323076;

    private readonly nint _format;
    private readonly nint _session;
    private readonly GCHandle _self;
    private nint _pixels;
    private bool _disposed;

    // Takes over the format description.
    public ApplePictureDecoder(nint format, int pixelFormat)
    {
        _format = format;
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        var number = CreateNumber(pixelFormat);
        var attributes = CreateDictionary(GetConstant(CoreVideo, "kCVPixelBufferPixelFormatTypeKey"), number);
        var callback = new DecompressionCallback((nint)(delegate* unmanaged[Cdecl]<nint, nint, int, uint, nint, MediaTime, MediaTime, void>)&OnDecoded, GCHandle.ToIntPtr(_self));
        nint session = 0;
        _session = VTDecompressionSessionCreate(0, format, 0, attributes, &callback, &session) == 0 ? session : 0;
        CFRelease(attributes);
        CFRelease(number);
    }

    // Returns a pixel buffer that is valid until the next call, or zero.
    public nint Decode(ReadOnlySpan<byte> picture)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        Clear();

        if (_session == 0 || picture.IsEmpty)
        {
            return 0;
        }

        fixed (byte* data = picture)
        {
            nint block = 0;
            nint sample = 0;
            var size = (nuint)picture.Length;

            // Without an allocator nothing frees the memory, which stays here until the picture is decoded.
            if (CMBlockBufferCreateWithMemoryBlock(0, data, size, NullAllocator, 0, 0, size, 0, &block) == 0)
            {
                if (CMSampleBufferCreateReady(0, block, _format, 1, 0, null, 1, &size, &sample) == 0)
                {
                    uint info;
                    _ = VTDecompressionSessionDecodeFrame(_session, sample, 0, 0, &info);
                    _ = VTDecompressionSessionWaitForAsynchronousFrames(_session);
                    CFRelease(sample);
                }

                CFRelease(block);
            }
        }

        return _pixels;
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
            VTDecompressionSessionInvalidate(_session);
            CFRelease(_session);
        }

        Clear();
        CFRelease(_format);
        _self.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDecoded(nint context, nint frame, int status, uint flags, nint pixels, MediaTime time, MediaTime duration)
    {
        if (status == 0 && pixels != 0 && GCHandle.FromIntPtr(context).Target is ApplePictureDecoder decoder)
        {
            decoder._pixels = CFRetain(pixels);
        }
    }

    private void Clear()
    {
        if (_pixels != 0)
        {
            CFRelease(_pixels);
            _pixels = 0;
        }
    }
}
