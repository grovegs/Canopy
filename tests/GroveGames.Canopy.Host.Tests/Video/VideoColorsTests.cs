using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed unsafe class VideoColorsTests
{
    private static byte[] ToBgra(byte[] light, byte[] color, int width, int height)
    {
        var target = new byte[width * height * 4];

        fixed (byte* first = light, second = color, third = target)
        {
            VideoColors.ToBgra(first, width, second, (width + 1) & ~1, third, width * 4, width, height);
        }

        return target;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(35)]
    public void ToBgra_EveryColor_IsCloseToTheExactOne(int width)
    {
        for (var u = 0; u < 256; u += 15)
        {
            for (var v = 0; v < 256; v += 15)
            {
                for (var y = 0; y < 256; y += 15)
                {
                    var light = new byte[width * 2];
                    var color = new byte[(width + 1) & ~1];
                    Array.Fill(light, (byte)y);

                    for (var i = 0; i < color.Length; i += 2)
                    {
                        (color[i], color[i + 1]) = ((byte)u, (byte)v);
                    }

                    var picture = ToBgra(light, color, width, 2);
                    var scaled = 1.164 * (y - 16);
                    double[] exact = [scaled + 2.017 * (u - 128), scaled - 0.392 * (u - 128) - 0.813 * (v - 128), scaled + 1.596 * (v - 128)];

                    for (var i = 0; i < picture.Length; i++)
                    {
                        var expected = i % 4 == 3 ? 255 : Math.Clamp(exact[i % 4], 0, 255);
                        Assert.InRange(picture[i], expected - 4, expected + 4);
                    }
                }
            }
        }
    }

    [Fact]
    public void ToBgra_TwoColors_KeepTheirPlaces()
    {
        var light = new byte[40 * 2];
        var color = new byte[40];
        Array.Fill(light, (byte)128);

        for (var i = 0; i < 20; i++)
        {
            color[i * 2] = 128;
            color[i * 2 + 1] = (byte)(i % 2 == 0 ? 60 : 200);
        }

        var picture = ToBgra(light, color, 40, 2);

        for (var i = 0; i < 80; i++)
        {
            Assert.Equal(i % 40 / 2 % 2 == 1, picture[i * 4 + 2] > 200);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(16)]
    [InlineData(54)]
    public void FromBt709_EveryColor_LooksTheSame(int width)
    {
        for (var number = 0; number < 512; number++)
        {
            double[] pixel = [(number & 7) * 36 / 255.0, (number >> 3 & 7) * 36 / 255.0, (number >> 6) * 36 / 255.0];
            var bright = 0.0722 * pixel[0] + 0.7152 * pixel[1] + 0.2126 * pixel[2];
            var light = new byte[width * 2];
            var color = new byte[width];
            Array.Fill(light, (byte)Math.Round(16 + 219 * bright));

            for (var i = 0; i < width; i++)
            {
                color[i] = (byte)Math.Round(128 + 224 * (i % 2 == 0 ? (pixel[0] - bright) / 1.8556 : (pixel[2] - bright) / 1.5748));
            }

            fixed (byte* first = light, second = color)
            {
                VideoColors.LightFromBt709(first, second, first, width);
                VideoColors.LightFromBt709(first + width, second, first + width, width);
                VideoColors.ColorFromBt709(second, width / 2);
            }

            var picture = ToBgra(light, color, width, 2);

            for (var i = 0; i < picture.Length; i++)
            {
                Assert.InRange(picture[i], (i % 4 == 3 ? 255 : pixel[i % 4] * 255) - 6, (i % 4 == 3 ? 255 : pixel[i % 4] * 255) + 6);
            }
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(37)]
    public void InterleaveAndSplit_TwoPlanes_TakeTurnsAndPart(int count)
    {
        var u = new byte[count];
        var v = new byte[count];
        var target = new byte[count * 2];

        for (var i = 0; i < count; i++)
        {
            (u[i], v[i]) = ((byte)i, (byte)(100 + i));
        }

        fixed (byte* first = u, second = v, third = target)
        {
            VideoColors.Interleave(first, second, third, count);
            new Span<byte>(first, count).Clear();
            new Span<byte>(second, count).Clear();
            VideoColors.Split(third, first, second, count);
        }

        for (var i = 0; i < count; i++)
        {
            Assert.Equal((i, 100 + i), (target[i * 2], target[i * 2 + 1]));
            Assert.Equal((i, 100 + i), (u[i], v[i]));
        }
    }
}
