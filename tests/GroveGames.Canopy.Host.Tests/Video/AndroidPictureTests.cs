using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed unsafe class AndroidPictureTests
{
    private const int Width = 38;
    private const int Height = 6;
    private const int Stride = 48;

    // c2.goldfish.h264.decoder in the emulator of Android 15, for a picture of 1178 x 2556.
    private const string EmulatorImage = "01000000030000009A040000FC090000080000000800000000000000010000009A040000010000000100000098F12D00010000004D0200000200000002000000FE6D3900010000004D02000002000000020000000000000000000000000000000000000000000000";

    private static byte[] Show(AndroidPicture picture, byte[] data)
    {
        byte[] colors = [];
        var target = new byte[Width * Height * RawPicture.PixelSize];

        fixed (byte* source = data, pixels = target)
        {
            picture.ToBgra(source, ref colors, pixels);
        }

        return target;
    }

    private static byte[] Fill(AndroidPlane light, AndroidPlane u, AndroidPlane v)
    {
        var data = new byte[Stride * Height * 2];

        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                data[light.Offset + y * light.Stride + x] = 81;
                data[u.Offset + y / 2 * u.Stride + x / 2 * u.Step] = 90;
                data[v.Offset + y / 2 * v.Stride + x / 2 * v.Step] = 240;
            }
        }

        return data;
    }

    [Theory]
    [InlineData(Stride * Height, 1, Stride * Height + 72, 1, 24)]
    [InlineData(Stride * Height + 72, 1, Stride * Height, 1, 24)]
    [InlineData(Stride * Height, 2, Stride * Height + 1, 2, Stride)]
    [InlineData(Stride * Height + 1, 2, Stride * Height, 2, Stride)]
    public void ToBgra_EveryOrderOfColors_IsRed(int u, int stepU, int v, int stepV, int stride)
    {
        var light = new AndroidPlane(0, 1, Stride);
        var first = new AndroidPlane(u, stepU, stride);
        var second = new AndroidPlane(v, stepV, stride);
        var data = Fill(light, first, second);
        var picture = new AndroidPicture(light, first, second, Width, Height);

        Assert.True(picture.Fits(data.Length));
        var pixels = Show(picture, data);

        for (var i = 0; i < pixels.Length; i += RawPicture.PixelSize)
        {
            Assert.InRange(pixels[i], 0, 4);
            Assert.InRange(pixels[i + 1], 0, 4);
            Assert.InRange(pixels[i + 2], 250, 255);
        }
    }

    [Fact]
    public void TryRead_ImageOfTheEmulator_FitsItsBuffer()
    {
        Assert.True(AndroidPicture.TryRead(Convert.FromHexString(EmulatorImage), 1178, 2556, out var picture));

        Assert.True(picture.Fits(1178 * 2556 * 3 / 2));
        Assert.False(picture.Fits(1178 * 2556 * 3 / 2 - 1));
    }

    [Fact]
    public void TryRead_NotAnImage_Fails()
    {
        Assert.False(AndroidPicture.TryRead([], Width, Height, out _));
        Assert.False(AndroidPicture.TryRead(new byte[104], Width, Height, out _));
    }

    [Fact]
    public void TryCreate_UnknownColors_Fails()
    {
        Assert.True(AndroidPicture.TryCreate(19, Stride, Height, Width, Height, out _));
        Assert.True(AndroidPicture.TryCreate(21, Stride, Height, Width, Height, out _));
        Assert.False(AndroidPicture.TryCreate(0x7F420888, Stride, Height, Width, Height, out _));
    }
}
