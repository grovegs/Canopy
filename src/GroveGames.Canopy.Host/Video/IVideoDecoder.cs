namespace GroveGames.Canopy.Host.Video;

internal interface IVideoDecoder : IDisposable
{
    bool TryDecode(ReadOnlySpan<byte> frame);
}
