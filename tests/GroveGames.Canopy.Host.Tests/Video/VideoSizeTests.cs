using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class VideoSizeTests
{
    // ffmpeg 9.1 with libx264 and h264_videotoolbox.
    [Theory]
    [InlineData("67640033ACD9404A0141E4BC0440000003004000001E03C60C6580", 1178, 2556)]
    [InlineData("2764001EAC5681906BE6B4", 390, 844)]
    [InlineData("6764002AACD940780227E5C044000003000400000301E03C60C658", 1920, 1080)]
    [InlineData("6742C01FD900A02FEA4C0440000003004000001E03C60C92", 638, 362)]
    public void TryRead_SequenceOfAnEncoder_IsTheVisibleSize(string sequence, int width, int height)
    {
        Assert.True(VideoSize.TryRead(Convert.FromHexString(sequence), out var actualWidth, out var actualHeight));
        Assert.Equal((width, height), (actualWidth, actualHeight));
    }

    [Theory]
    [InlineData("")]
    [InlineData("67")]
    [InlineData("67640028")]
    [InlineData("6764002800000000000000")]
    [InlineData("68EE3C80")]
    public void TryRead_NotASequence_Fails(string sequence)
    {
        Assert.False(VideoSize.TryRead(Convert.FromHexString(sequence), out _, out _));
    }
}
