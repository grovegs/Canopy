namespace GroveGames.Canopy.Host.Video;

internal interface IVideoEncoder : IDisposable
{
    int BitRate { get; }

    bool CanSubmit { get; }

    void SetBitRate(int bitRate);

    void RequestKeyFrame();

    bool TrySubmit(ReadOnlySpan<byte> frame, long time);
    bool TrySubmit(nint picture, long time);

    bool TryTake(ref byte[] buffer, out int length);
}
