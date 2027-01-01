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
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    [InlineData(16, 2)]
    [InlineData(53, 3)]
    public void FromBgra_EveryColor_LooksTheSame(int width, int height)
    {
        for (var number = 0; number < 512; number++)
        {
            byte[] pixel = [(byte)((number & 7) * 36), (byte)((number >> 3 & 7) * 36), (byte)((number >> 6) * 36), 255];
            var source = new byte[width * height * 4];

            for (var i = 0; i < source.Length; i++)
            {
                source[i] = pixel[i % 4];
            }

            byte[] frame = [];
            var length = Nv12Picture.FromBgra(source, width, height, ref frame);
            var picture = new byte[source.Length];

            fixed (byte* target = picture)
            {
                Assert.True(Nv12Picture.TryShow(frame.AsSpan(0, length), (nint)target, width * 4));
            }

            for (var i = 0; i < picture.Length; i++)
            {
                Assert.InRange(picture[i], pixel[i % 4] - 5, pixel[i % 4] + 5);
            }
        }
    }

    [Fact]
    public void FromBgra_WideAndNarrow_AreTheSame()
    {
        const int Width = 64;
        const int Height = 6;
        var source = new byte[Width * Height * 4];
        new Random(1).NextBytes(source);
        byte[] wide = [];
        Nv12Picture.FromBgra(source, Width, Height, ref wide);

        for (var x = 0; x < Width; x += 2)
        {
            var part = new byte[2 * Height * 4];

            for (var y = 0; y < Height; y++)
            {
                source.AsSpan((y * Width + x) * 4, 8).CopyTo(part.AsSpan(y * 8));
            }

            byte[] narrow = [];
            Nv12Picture.FromBgra(part, 2, Height, ref narrow);

            for (var y = 0; y < Height * 3 / 2; y++)
            {
                Assert.Equal(narrow.AsSpan(Nv12Picture.HeaderSize + y * 2, 2), wide.AsSpan(Nv12Picture.HeaderSize + y * Width + x, 2));
            }
        }
    }

    [Fact]
    public void FromBgra_ManyPictures_AllocatesNothing()
    {
        var source = new byte[320 * 200 * 4];
        byte[] frame = [];
        Nv12Picture.FromBgra(source, 320, 200, ref frame);
        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 100; i++)
            {
                Nv12Picture.FromBgra(source, 320, 200, ref frame);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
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
