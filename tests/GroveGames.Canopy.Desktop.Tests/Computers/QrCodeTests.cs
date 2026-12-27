using GroveGames.Canopy.Desktop.Computers;

namespace GroveGames.Canopy.Desktop.Tests.Computers;

public sealed class QrCodeTests
{
    private static string Draw(QrCode code)
    {
        return string.Join('\n', Enumerable.Range(0, code.Size).Select(y => string.Concat(Enumerable.Range(0, code.Size).Select(x => code[x, y] ? '#' : '.'))));
    }

    [Fact]
    public void Constructor_ShortText_DrawsTheKnownCode()
    {
        // Read back with the QR detector of CoreImage on macOS 15.
        const string Expected = """
            #######.....#.#######
            #.....#.##.#..#.....#
            #.###.#....#..#.###.#
            #.###.#..#.#..#.###.#
            #.###.#.#..##.#.###.#
            #.....#..#.#..#.....#
            #######.#.#.#.#######
            ..........#..........
            #.#.#.#...#.#...#..#.
            ..#.#....#.#.#.#.#.##
            .##.###....#.###.####
            .####...######.##...#
            ##.#..######.###....#
            ........###...##..###
            #######...#.#...#..##
            #.....#.......#....##
            #.###.#.##..#.#....##
            #.###.#...##.#..#.##.
            #.###.#.#..#.#####..#
            #.....#...####.#...#.
            #######.##.#.##.##.##
            """;

        Assert.Equal(Expected, Draw(new QrCode("canopy")), ignoreLineEndingDifferences: true);
    }

    [Theory]
    [InlineData(14, 21)]
    [InlineData(15, 25)]
    [InlineData(213, 57)]
    [InlineData(214, 61)]
    [InlineData(666, 97)]
    public void Constructor_LongerText_GrowsTheCode(int length, int size)
    {
        Assert.Equal(size, new QrCode(new string('a', length)).Size);
    }

    [Fact]
    public void Constructor_TextTooLong_Throws()
    {
        Assert.Throws<ArgumentException>(static () => new QrCode(new string('a', 667)));
    }
}
