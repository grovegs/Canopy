using System.Buffers.Binary;

namespace GroveGames.Canopy.Host.Video;

internal readonly unsafe struct AndroidPicture
{
    private const int PlanarColors = 19;
    private const int SemiPlanarColors = 21;
    private const int YuvImage = 1;
    private const int ImageHeader = 24;
    private const int PlaneSize = 20;

    private readonly AndroidPlane _light;
    private readonly AndroidPlane _u;
    private readonly AndroidPlane _v;
    private readonly int _width;
    private readonly int _height;

    public AndroidPicture(AndroidPlane light, AndroidPlane u, AndroidPlane v, int width, int height)
    {
        _light = light;
        _u = u;
        _v = v;
        _width = width;
        _height = height;
    }

    // The image of a format is what getOutputImage() of Android reads: a header, and an offset, two steps and two scales for each plane.
    public static bool TryRead(ReadOnlySpan<byte> image, int width, int height, out AndroidPicture picture)
    {
        picture = default;

        if (image.Length < ImageHeader + 3 * PlaneSize || Read(image, 0) != YuvImage || Read(image, 4) < 3 || Read(image, 16) != 8 || Read(image, 20) != 8)
        {
            return false;
        }

        for (var i = 1; i < 3; i++)
        {
            if (Read(image, ImageHeader + i * PlaneSize + 12) != 2 || Read(image, ImageHeader + i * PlaneSize + 16) != 2)
            {
                return false;
            }
        }

        picture = new AndroidPicture(ReadPlane(image, 0), ReadPlane(image, 1), ReadPlane(image, 2), width, height);
        return picture._light.Step == 1;
    }

    public static bool TryCreate(int colors, int stride, int rows, int width, int height, out AndroidPicture picture)
    {
        var start = (long)stride * rows;
        var half = (stride + 1) / 2;
        picture = colors == PlanarColors
            ? new AndroidPicture(new AndroidPlane(0, 1, stride), new AndroidPlane(start, 1, half), new AndroidPlane(start + (long)half * ((rows + 1) / 2), 1, half), width, height)
            : new AndroidPicture(new AndroidPlane(0, 1, stride), new AndroidPlane(start, 2, stride), new AndroidPlane(start + 1, 2, stride), width, height);
        return colors is PlanarColors or SemiPlanarColors;
    }

    public bool Fits(long length)
    {
        var columns = (_width + 1) / 2;
        var rows = (_height + 1) / 2;
        return _width > 0 && _light.Offset >= 0 && _u.Offset >= 0 && _v.Offset >= 0
            && _light.Stride >= _width && _u.Step > 0 && _v.Step > 0 && _u.Stride >= columns && _v.Stride >= columns
            && _light.GetEnd(_width, _height) <= length && _u.GetEnd(columns, rows) <= length && _v.GetEnd(columns, rows) <= length;
    }

    public void ToBgra(byte* data, ref byte[] colors, byte* target)
    {
        ArgumentNullException.ThrowIfNull(colors);

        var targetStride = (nint)_width * RawPicture.PixelSize;

        if (_u.Step == 2 && _v.Step == 2 && _v.Offset == _u.Offset + 1 && _v.Stride == _u.Stride)
        {
            VideoColors.ToBgra(data + _light.Offset, _light.Stride, data + _u.Offset, _u.Stride, target, targetStride, _width, _height);
            return;
        }

        var count = (_width + 1) / 2;

        if (colors.Length < count * 2)
        {
            colors = new byte[count * 2];
        }

        fixed (byte* color = colors)
        {
            for (var y = 0; y < _height; y += 2)
            {
                Gather(data + _u.Offset + (nint)(y / 2) * _u.Stride, data + _v.Offset + (nint)(y / 2) * _v.Stride, color, count);
                VideoColors.ToBgra(data + _light.Offset + (nint)y * _light.Stride, _light.Stride, color, 0, target + y * targetStride, targetStride, _width, Math.Min(2, _height - y));
            }
        }
    }

    private static int Read(ReadOnlySpan<byte> image, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(image[offset..]);
    }

    private static AndroidPlane ReadPlane(ReadOnlySpan<byte> image, int index)
    {
        var plane = image[(ImageHeader + index * PlaneSize)..];
        return new AndroidPlane(BinaryPrimitives.ReadUInt32LittleEndian(plane), Read(plane, 4), Read(plane, 8));
    }

    private void Gather(byte* u, byte* v, byte* target, int count)
    {
        if (_u.Step == 1 && _v.Step == 1)
        {
            VideoColors.Interleave(u, v, target, count);
            return;
        }

        for (var x = 0; x < count; x++)
        {
            target[x * 2] = u[x * _u.Step];
            target[x * 2 + 1] = v[x * _v.Step];
        }
    }
}
