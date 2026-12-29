namespace GroveGames.Canopy.Host.Video;

internal readonly struct AndroidPlane
{
    private readonly long _offset;
    private readonly int _step;
    private readonly int _stride;

    public long Offset => _offset;
    public int Step => _step;
    public int Stride => _stride;

    public AndroidPlane(long offset, int step, int stride)
    {
        _offset = offset;
        _step = step;
        _stride = stride;
    }

    public long GetEnd(int width, int height)
    {
        return _offset + (long)_stride * (height - 1) + (long)_step * (width - 1) + 1;
    }
}
