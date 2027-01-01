using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Video;

internal static class VideoCodec
{
    private static bool HasHardware => OpenH264.IsAllowed && (OperatingSystem.IsWindows() ? WindowsMedia.HasEncoder : OperatingSystem.IsLinux() && LinuxMedia.HasEncoder);

    public static bool CanEncode => AppleMedia.IsSupported || HasHardware || OpenH264.IsReady;
    public static bool CanDecode => AppleMedia.IsSupported || AndroidMedia.IsSupported || OpenH264.IsReady;

    public static IVideoEncoder CreateEncoder(int bitRate, Action encoded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);
        ArgumentNullException.ThrowIfNull(encoded);

        return AppleMedia.IsSupported ? new AppleVideoEncoder(bitRate, encoded) : new VideoEncoder(bitRate, encoded);
    }

    public static IVideoSession OpenSession(int width, int height, int bitRate, bool avoidsHardware)
    {
        if (!avoidsHardware && HasHardware)
        {
            IVideoSession? session = OperatingSystem.IsWindows() ? new WindowsVideoSession(width, height, bitRate, isHardware: true)
                : OperatingSystem.IsLinux() ? new LinuxVideoSession(width, height, bitRate, LinuxMedia.Encoders.AsSpan()) : null;

            if (session is { IsOpen: true })
            {
                return session;
            }

            session?.Dispose();
        }

        return new OpenH264Session(width, height, bitRate);
    }

    public static IVideoDecoder CreateDecoder(FrameBuffer pictures, Action decoded)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(decoded);

        return AppleMedia.IsSupported ? new AppleVideoDecoder(pictures, decoded)
            : AndroidMedia.IsSupported ? new AndroidVideoDecoder(pictures, decoded)
            : new OpenH264Decoder(pictures, decoded);
    }
}
