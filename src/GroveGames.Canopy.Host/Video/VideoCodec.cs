using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Video;

internal static class VideoCodec
{
    public static bool CanEncode => AppleMedia.IsSupported || OpenH264.IsReady;
    public static bool CanDecode => AppleMedia.IsSupported || AndroidMedia.IsSupported || OpenH264.IsReady;

    public static IVideoEncoder CreateEncoder(int bitRate, Action encoded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);
        ArgumentNullException.ThrowIfNull(encoded);

        return AppleMedia.IsSupported ? new AppleVideoEncoder(bitRate, encoded) : new OpenH264Encoder(bitRate, encoded);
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
