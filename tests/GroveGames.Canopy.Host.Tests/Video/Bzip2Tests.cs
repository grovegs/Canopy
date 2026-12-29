using System.Text;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class Bzip2Tests
{
    // libbzip2 1.0.8
    private const string Archive = "QlpoOTFBWSZTWTtOHsYAAJF/////////////////////////////////////////////sAF7QWEAAAAAAAAAABMAAAAAAAAAAAmAAAAAAAAAAAAAAAAAAEwEwVSg/VG/1UIMCYQxMTAmACNNMJkwIwAEaaYBGBBiMCYhkwAAAAAAABMJgTAAAARhMIMmBMgSlG1SIyaaaNA2p+qAAAGgDQANAANDQDJoeoA0NGgAAAAAAAAAAAAAAAAAAAAAA1ERLGK6enuOR18fY8/R9/kEBIZFAyOSSWTSeCdyhyUyqVyycgIRQCEHCNH6AgoXZ7SH2+aAckAAAAOYABygAAABhhhhhg9AhCHCaxCEOEdTyewc+n9AoNCodEjQEISCo1H/zt27pLIFVbRxpEVW1aBjQjTGMEbaQY2xjTGNscVVVxVVXFVVcaVVccpVLplNp1PqELUalU6pVatV6xWa1W65XYavV+wQ9hsVjslls1niIm0RVp/aTd4A8tYCEKAgwHiehtXoBBotjpu4AIRYCFvvICD5cY0BC5vcXdH4BC6vsYAhGQACDoBCGQEFQELveH8BCNegEIfogIQhwvYSOI+IQhwnJVc3R1dva7vDz7vf8Hp7+L4+vz/AQMFBwkLDQ8RExUXGRs5Oz0/QUNFR0lLTU9RU1VXWVtdX2FjZWdpa21vcXN1d3l7fX+Bg4WHiYuNj5GTlZeZm52foaOlp6mrra+xs7W3ubu9v8HDxcfJy83O5dEP09XX2dvd3+Hj5ef+9PX29/j5FQH6nP/9/n6LuSKcKEgdpw9jA";

    [Fact]
    public void Decompress_ArchiveOfTheRealTool_IsTheOriginal()
    {
        var expected = new List<byte>();

        for (var i = 0; i < 40; i++)
        {
            expected.AddRange(Encoding.ASCII.GetBytes($"{i} leaves on the canopy, "));
        }

        expected.AddRange(Enumerable.Repeat((byte)'a', 1000));
        expected.AddRange("bbbbccccc"u8.ToArray());
        expected.AddRange(Enumerable.Range(0, 256).Select(static value => (byte)value));

        Assert.Equal(expected, Bzip2.Decompress(Convert.FromBase64String(Archive)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(200)]
    public void Decompress_CutArchive_Throws(int length)
    {
        Assert.Throws<InvalidDataException>(() => Bzip2.Decompress(Convert.FromBase64String(Archive)[..length]));
    }
}
