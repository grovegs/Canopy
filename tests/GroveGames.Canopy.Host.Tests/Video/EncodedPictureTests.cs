using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class EncodedPictureTests
{
    private const string Picture = "0000000168EE3C80" + "00000165888040";

    private static byte[] Convert(string encoded, string header = "")
    {
        byte[] buffer = [];
        var length = EncodedPicture.Convert(System.Convert.FromHexString(encoded), System.Convert.FromHexString(header), ref buffer);
        return buffer[..length];
    }

    // ffmpeg 9.1 with libx264 and h264_videotoolbox.
    [Theory]
    [InlineData("67640033ACD9404A0141E4BC0440000003004000001E03C60C6580", 1178, 2556)]
    [InlineData("2764001EAC5681906BE6B4", 390, 844)]
    [InlineData("6764002AACD940780227E5C044000003000400000301E03C60C658", 1920, 1080)]
    [InlineData("6742C01FD900A02FEA4C0440000003004000001E03C60C92", 638, 362)]
    public void Convert_SequenceOfAnEncoder_KeepsTheSizeAndSaysOurColors(string sequence, int width, int height)
    {
        ReadOnlySpan<byte> frame = Convert("00000001" + sequence + Picture);

        Assert.True(VideoStream.IsStart(frame));
        Assert.True(VideoStream.TryReadPart(ref frame, out var part));
        Assert.True(VideoSize.TryRead(part, out var actualWidth, out var actualHeight, out var references, out var bitCount));
        Assert.Equal((width, height), (actualWidth, actualHeight));
        var bits = new VideoBits(part[4..]);

        for (var i = 0; i < bitCount; i++)
        {
            bits.Read(1);
        }

        Assert.Equal((0b1001, 5, 0b01, 1, 1, 6), (bits.Read(4), bits.Read(3), bits.Read(2), bits.Read(8), bits.Read(8), bits.Read(8)));
        Assert.Equal(0b11, bits.Read(7));
        Assert.Equal((0, 0, 16, 16, 0, Math.Max(references, 1)), (bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber()));
        Assert.Equal(1, bits.Read(1));
        Assert.False(bits.IsBroken);
    }

    [Fact]
    public void Convert_ShortMarksAndExtraParts_LeavesOnlyWhatADeviceNeeds()
    {
        var frame = Convert("0000000109F0" + "00000106051122" + "0000016588804000" + "0000010C FF80".Replace(" ", ""));

        Assert.Equal("0000000165888040", System.Convert.ToHexString(frame));
    }

    [Fact]
    public void Convert_KeyPictureWithoutTheSequence_GetsItFromTheHeader()
    {
        const string Header = "000000012764001EAC5681906BE6B4" + "0000000168EE3C80";

        Assert.True(VideoStream.IsStart(Convert("00000165888040", Header)));
        Assert.False(VideoStream.IsStart(Convert("00000141888040", Header)));
    }

    [Fact]
    public void Convert_NotAStream_IsEmpty()
    {
        Assert.Empty(Convert("01020304"));
        Assert.Empty(Convert(""));
    }
}
