using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Games;

// Turns an IOSurface into a JPEG with the Mac's media hardware.
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacFrameEncoder : IDisposable
{
    private const string VideoToolbox = "/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox";
    private const string CoreMedia = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Jpeg = 0x6A706567;
    private const int DoubleNumber = 13;
    private const uint ValidTime = 1;
    private const int FramesPerSecond = 60;
    private const double Quality = 0.8;

    private readonly nint _session;
    private readonly GCHandle _self;
    private byte[] _buffer;
    private int _length;
    private long _number;
    private bool _disposed;

    public MacFrameEncoder(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        _buffer = [];
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        nint session;

        if (VTCompressionSessionCreate(0, width, height, Jpeg, 0, 0, 0, &OnEncoded, GCHandle.ToIntPtr(_self), &session) != 0)
        {
            return;
        }

        _session = session;
        var quality = Quality;
        var number = CFNumberCreate(0, DoubleNumber, &quality);
        var library = NativeLibrary.Load(VideoToolbox);
        _ = VTSessionSetProperty(session, *(nint*)NativeLibrary.GetExport(library, "kVTCompressionPropertyKey_Quality"), number);
        CFRelease(number);
    }

    // The frame is valid until the next call.
    public bool TryEncode(nint surface, out ReadOnlySpan<byte> frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        frame = default;
        nint pixels;

        if (_session == 0 || CVPixelBufferCreateWithIOSurface(0, surface, 0, &pixels) != 0)
        {
            return false;
        }

        _length = 0;
        var time = new MediaTime(_number++, FramesPerSecond, ValidTime);
        var result = VTCompressionSessionEncodeFrame(_session, pixels, time, default, 0, 0, null);

        // Also waits for the callback.
        _ = VTCompressionSessionCompleteFrames(_session, default);
        CFRelease(pixels);

        if (result != 0 || _length == 0)
        {
            return false;
        }

        frame = _buffer.AsSpan(0, _length);
        return true;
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
            VTCompressionSessionInvalidate(_session);
            CFRelease(_session);
        }

        _self.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEncoded(nint context, nint frame, int status, uint flags, nint sample)
    {
        if (status == 0 && sample != 0 && GCHandle.FromIntPtr(context).Target is MacFrameEncoder encoder)
        {
            encoder.Copy(CMSampleBufferGetDataBuffer(sample));
        }
    }

    private void Copy(nint data)
    {
        if (data == 0)
        {
            return;
        }

        var length = (int)CMBlockBufferGetDataLength(data);

        if (_buffer.Length < length)
        {
            _buffer = new byte[length * 2];
        }

        fixed (byte* target = _buffer)
        {
            _length = CMBlockBufferCopyDataBytes(data, 0, (nuint)length, target) == 0 ? length : 0;
        }
    }

    [LibraryImport(VideoToolbox)]
    private static partial int VTCompressionSessionCreate(nint allocator, int width, int height, uint codec, nint specification, nint attributes, nint dataAllocator, delegate* unmanaged[Cdecl]<nint, nint, int, uint, nint, void> callback, nint context, nint* session);

    [LibraryImport(VideoToolbox)]
    private static partial int VTSessionSetProperty(nint session, nint key, nint value);

    [LibraryImport(VideoToolbox)]
    private static partial int VTCompressionSessionEncodeFrame(nint session, nint pixels, MediaTime time, MediaTime duration, nint properties, nint frame, uint* flags);

    [LibraryImport(VideoToolbox)]
    private static partial int VTCompressionSessionCompleteFrames(nint session, MediaTime until);

    [LibraryImport(VideoToolbox)]
    private static partial void VTCompressionSessionInvalidate(nint session);

    [LibraryImport(CoreVideo)]
    private static partial int CVPixelBufferCreateWithIOSurface(nint allocator, nint surface, nint attributes, nint* pixels);

    [LibraryImport(CoreMedia)]
    private static partial nint CMSampleBufferGetDataBuffer(nint sample);

    [LibraryImport(CoreMedia)]
    private static partial nuint CMBlockBufferGetDataLength(nint buffer);

    [LibraryImport(CoreMedia)]
    private static partial int CMBlockBufferCopyDataBytes(nint buffer, nuint offset, nuint length, byte* target);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFNumberCreate(nint allocator, nint type, void* value);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint handle);
}
