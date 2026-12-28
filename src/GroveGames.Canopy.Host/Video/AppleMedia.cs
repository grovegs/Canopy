using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Video;

// The parts of the media frameworks of macOS and iOS that video needs.
internal static unsafe partial class AppleMedia
{
    public const string VideoToolbox = "/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox";
    public const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string CoreMedia = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int IntNumber = 9;

    public static bool IsSupported { get; } = (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        && NativeLibrary.TryLoad(VideoToolbox, out _) && NativeLibrary.TryLoad(CoreMedia, out _) && NativeLibrary.TryLoad(CoreVideo, out _) && NativeLibrary.TryLoad(CoreFoundation, out _);

    public static nint True { get; } = IsSupported ? GetConstant(CoreFoundation, "kCFBooleanTrue") : 0;

    // Memory with this allocator is not freed by the framework.
    public static nint NullAllocator { get; } = IsSupported ? GetConstant(CoreFoundation, "kCFAllocatorNull") : 0;
    public static nint False { get; } = IsSupported ? GetConstant(CoreFoundation, "kCFBooleanFalse") : 0;

    // A CFString or another constant object of a framework. Zero when this version of the system does not have it.
    public static nint GetConstant(string library, string name)
    {
        return NativeLibrary.TryGetExport(NativeLibrary.Load(library), name, out var address) ? *(nint*)address : 0;
    }

    // The caller releases it.
    public static nint CreateNumber(int value)
    {
        return CFNumberCreate(0, IntNumber, &value);
    }

    // The caller releases it.
    public static nint CreateDictionary(nint key, nint value)
    {
        return CreateDictionary([key], [value]);
    }

    // The caller releases it.
    public static nint CreateDictionary(ReadOnlySpan<nint> keys, ReadOnlySpan<nint> values)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(values.Length, keys.Length);

        var library = NativeLibrary.Load(CoreFoundation);

        fixed (nint* key = keys, value = values)
        {
            return CFDictionaryCreate(0, key, value, keys.Length, NativeLibrary.GetExport(library, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(library, "kCFTypeDictionaryValueCallBacks"));
        }
    }

    [LibraryImport(VideoToolbox)]
    public static partial int VTCompressionSessionCreate(nint allocator, int width, int height, uint codec, nint specification, nint attributes, nint dataAllocator, delegate* unmanaged[Cdecl]<nint, nint, int, uint, nint, void> callback, nint context, nint* session);

    [LibraryImport(VideoToolbox)]
    public static partial int VTSessionSetProperty(nint session, nint key, nint value);

    [LibraryImport(VideoToolbox)]
    public static partial int VTCompressionSessionEncodeFrame(nint session, nint pixels, MediaTime time, MediaTime duration, nint properties, nint frame, uint* flags);

    [LibraryImport(VideoToolbox)]
    public static partial int VTCompressionSessionCompleteFrames(nint session, MediaTime until);

    [LibraryImport(VideoToolbox)]
    public static partial void VTCompressionSessionInvalidate(nint session);

    [LibraryImport(VideoToolbox)]
    public static partial int VTDecompressionSessionCreate(nint allocator, nint format, nint specification, nint attributes, DecompressionCallback* callback, nint* session);

    [LibraryImport(VideoToolbox)]
    public static partial int VTDecompressionSessionDecodeFrame(nint session, nint sample, uint flags, nint frame, uint* info);

    [LibraryImport(VideoToolbox)]
    public static partial int VTDecompressionSessionWaitForAsynchronousFrames(nint session);

    [LibraryImport(VideoToolbox)]
    public static partial void VTDecompressionSessionInvalidate(nint session);

    [LibraryImport(VideoToolbox)]
    public static partial int VTPixelTransferSessionCreate(nint allocator, nint* session);

    [LibraryImport(VideoToolbox)]
    public static partial int VTPixelTransferSessionTransferImage(nint session, nint source, nint target);

    [LibraryImport(VideoToolbox)]
    public static partial void VTPixelTransferSessionInvalidate(nint session);

    [LibraryImport(CoreMedia)]
    public static partial int CMVideoFormatDescriptionCreate(nint allocator, uint codec, int width, int height, nint extensions, nint* format);

    [LibraryImport(CoreMedia)]
    public static partial int CMVideoFormatDescriptionCreateFromH264ParameterSets(nint allocator, nuint count, byte** sets, nuint* sizes, int lengthSize, nint* format);

    [LibraryImport(CoreMedia)]
    public static partial int CMVideoFormatDescriptionGetH264ParameterSetAtIndex(nint format, nuint index, byte** set, nuint* size, nuint* count, int* lengthSize);

    [LibraryImport(CoreMedia)]
    public static partial int CMBlockBufferCreateWithMemoryBlock(nint allocator, void* memory, nuint length, nint memoryAllocator, nint source, nuint offset, nuint dataLength, uint flags, nint* buffer);

    [LibraryImport(CoreMedia)]
    public static partial int CMSampleBufferCreateReady(nint allocator, nint data, nint format, nint samples, nint timings, nint* timing, nint sizes, nuint* size, nint* sample);

    [LibraryImport(CoreMedia)]
    public static partial nint CMSampleBufferGetDataBuffer(nint sample);

    [LibraryImport(CoreMedia)]
    public static partial nint CMSampleBufferGetFormatDescription(nint sample);

    [LibraryImport(CoreMedia)]
    public static partial nuint CMBlockBufferGetDataLength(nint buffer);

    [LibraryImport(CoreMedia)]
    public static partial int CMBlockBufferCopyDataBytes(nint buffer, nuint offset, nuint length, byte* target);

    [LibraryImport(CoreVideo)]
    public static partial void CVBufferSetAttachment(nint buffer, nint key, nint value, uint mode);

    [LibraryImport(CoreVideo)]
    public static partial int CVPixelBufferPoolCreate(nint allocator, nint poolAttributes, nint attributes, nint* pool);

    [LibraryImport(CoreVideo)]
    public static partial int CVPixelBufferPoolCreatePixelBuffer(nint allocator, nint pool, nint* pixels);

    [LibraryImport(CoreVideo)]
    public static partial int CVPixelBufferCreateWithIOSurface(nint allocator, nint surface, nint attributes, nint* pixels);

    [LibraryImport(CoreVideo)]
    public static partial nint CVPixelBufferGetIOSurface(nint pixels);

    [LibraryImport(CoreVideo)]
    public static partial int CVPixelBufferLockBaseAddress(nint pixels, ulong flags);

    [LibraryImport(CoreVideo)]
    public static partial int CVPixelBufferUnlockBaseAddress(nint pixels, ulong flags);

    [LibraryImport(CoreVideo)]
    public static partial byte* CVPixelBufferGetBaseAddress(nint pixels);

    [LibraryImport(CoreVideo)]
    public static partial byte* CVPixelBufferGetBaseAddressOfPlane(nint pixels, nuint plane);

    [LibraryImport(CoreVideo)]
    public static partial nuint CVPixelBufferGetBytesPerRow(nint pixels);

    [LibraryImport(CoreVideo)]
    public static partial nuint CVPixelBufferGetWidth(nint pixels);

    [LibraryImport(CoreVideo)]
    public static partial nuint CVPixelBufferGetHeight(nint pixels);

    [LibraryImport(CoreFoundation)]
    public static partial nint CFRetain(nint handle);

    [LibraryImport(CoreFoundation)]
    public static partial void CFRelease(nint handle);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFNumberCreate(nint allocator, nint type, void* value);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCallbacks, nint valueCallbacks);
}
