namespace GroveGames.Canopy.Host.Video;

internal interface IVideoSession : IDisposable
{
    bool IsOpen { get; }
    int Width { get; }
    int Height { get; }

    void SetBitRate(int bitRate);
    int Encode(ReadOnlySpan<byte> picture, long time, bool isKeyFrame, ref byte[] buffer);
}
