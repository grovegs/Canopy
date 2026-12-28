using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class AppleVideoTests
{
    // 256 x 64 with four areas of one color each, made with SkiaSharp.
    private const string Picture = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCABAAQADASIAAhEBAxEB/8QAGAABAAMBAAAAAAAAAAAAAAAAAAYICgn/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAGQEBAQADAQAAAAAAAAAAAAAAAAgDBgoJ/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAwDAQACEQMRAD8AtwAk9UgAAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB2IAY3lOAAAAAAzhgK0R2AAAAAAvAAyNTAAAAAARMBJbpIAAAAAAdiAGN5TgAAAAAM4YCtEdgAAAAALwAMjUwAAAAAETASW6SAAAAAAHYgBjeU4AAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB//Z";
    private static readonly byte[][] s_colors = [[96, 160, 232], [33, 36, 20], [90, 100, 60], [0, 0, 255]];

    public AppleVideoTests()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have it.");
    }

    [Fact]
    public void Decode_WhatWasEncoded_HasTheSameColors()
    {
        using var encoder = new AppleVideoEncoder(4_000_000);
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        Assert.True(encoder.TryEncode(Convert.FromBase64String(Picture), 0, out var frame));

        Assert.True(decoder.TryDecode(frame.Span, ref picture, out var length));

        Assert.True(RawPicture.TryRead(picture.AsSpan(0, length), out var width, out var height));
        Assert.Equal((256, 64), (width, height));

        for (var i = 0; i < s_colors.Length; i++)
        {
            var pixel = picture.AsSpan(RawPicture.HeaderSize + (32 * width + i * 64 + 32) * RawPicture.PixelSize, 3);

            for (var channel = 0; channel < 3; channel++)
            {
                Assert.InRange(pixel[channel], s_colors[i][channel] - 6, s_colors[i][channel] + 6);
            }
        }
    }

    [Fact]
    public void Encode_OnlyTheFirstFrameAndRequestedOnes_NeedNoOthers()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000);
        var starts = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            if (i == 3)
            {
                encoder.RequestKeyFrame();
            }

            Assert.True(encoder.TryEncode(jpeg, i * 16, out var frame));
            starts.Add(AppleVideoDecoder.IsStart(frame.Span));
        }

        Assert.Equal([true, false, false, true], starts);
    }

    [Fact]
    public void Decode_WithoutTheStart_FailsAndGoesOnWithTheNextStart()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000);
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        encoder.TryEncode(jpeg, 0, out _);
        encoder.TryEncode(jpeg, 16, out var second);
        Assert.False(decoder.TryDecode(second.Span, ref picture, out _));
        Assert.False(decoder.TryDecode([1, 2, 3], ref picture, out _));

        encoder.RequestKeyFrame();
        encoder.TryEncode(jpeg, 32, out var start);

        Assert.True(decoder.TryDecode(start.Span, ref picture, out _));
    }

    [Fact]
    public void Encode_NotAJpeg_Fails()
    {
        using var encoder = new AppleVideoEncoder(4_000_000);

        Assert.False(encoder.TryEncode([1, 2, 3, 4], 0, out _));
    }

    [Fact]
    public void EncodeAndDecode_ManyFrames_AllocateNothing()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000);
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        Run(0);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Run(1);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run(int round)
        {
            for (var i = 0; i < 60; i++)
            {
                encoder.TryEncode(jpeg, (round * 60 + i) * 16, out var frame);
                decoder.TryDecode(frame.Span, ref picture, out _);
            }
        }
    }
}
