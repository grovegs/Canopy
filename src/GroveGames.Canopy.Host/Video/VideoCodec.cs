using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Video;

internal static class VideoCodec
{
    public static bool CanEncode => AppleMedia.IsSupported;
    public static bool CanDecode => AppleMedia.IsSupported || AndroidMedia.IsSupported;

    public static IVideoEncoder CreateEncoder(int bitRate, Action encoded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);
        ArgumentNullException.ThrowIfNull(encoded);

        return new AppleVideoEncoder(bitRate, encoded);
    }

    public static IVideoDecoder CreateDecoder(FrameBuffer pictures, Action decoded)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(decoded);

        return AndroidMedia.IsSupported ? new AndroidVideoDecoder(pictures, decoded) : new AppleVideoDecoder(pictures, decoded);
    }
}
