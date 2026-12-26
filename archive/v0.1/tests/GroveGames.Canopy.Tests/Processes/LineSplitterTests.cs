using System.Text;
using GroveGames.Canopy.Processes;

namespace GroveGames.Canopy.Tests.Processes;

public sealed class LineSplitterTests
{
    [Fact]
    public void TryReadLine_MultipleLinesInOneRead_ReturnsEachLine()
    {
        // Arrange
        using var splitter = new LineSplitter();
        Feed(splitter, "one\ntwo\nthree\n");

        // Act
        var lines = ReadLines(splitter);

        // Assert
        Assert.Equal(["one", "two", "three"], lines);
    }

    [Fact]
    public void TryReadLine_LineSplitAcrossReads_ReturnsWholeLine()
    {
        // Arrange
        using var splitter = new LineSplitter();

        // Act
        Feed(splitter, "{\"type\":");
        var beforeNewLine = ReadLines(splitter);
        Feed(splitter, "\"user\"}\nnext");
        var afterNewLine = ReadLines(splitter);

        // Assert
        Assert.Empty(beforeNewLine);
        Assert.Equal(["{\"type\":\"user\"}"], afterNewLine);
    }

    [Fact]
    public void TryReadLine_CrLfTerminator_TrimsCarriageReturn()
    {
        // Arrange
        using var splitter = new LineSplitter();
        Feed(splitter, "a\r\n\r\nb\r\n");

        // Act
        var lines = ReadLines(splitter);

        // Assert
        Assert.Equal(["a", "", "b"], lines);
    }

    [Fact]
    public void GetWriteMemory_LineLongerThanBuffer_GrowsAndKeepsLineIntact()
    {
        // Arrange
        using var splitter = new LineSplitter();
        var longLine = new string('x', 100_000);

        // Act
        Feed(splitter, longLine);
        Feed(splitter, "\nshort\n");
        var lines = ReadLines(splitter);

        // Assert
        Assert.Equal([longLine, "short"], lines);
    }

    [Fact]
    public void GetWriteMemory_ManySmallLines_ReusesBufferWithoutLosingData()
    {
        // Arrange
        using var splitter = new LineSplitter();
        var expected = new List<string>();
        var actual = new List<string>();

        // Act
        for (var i = 0; i < 5000; i++)
        {
            var line = $"line-{i}";
            expected.Add(line);
            Feed(splitter, line + "\n");
            actual.AddRange(ReadLines(splitter));
        }

        // Assert
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void TryReadRemainder_NoTrailingNewLine_ReturnsLastLineOnce()
    {
        // Arrange
        using var splitter = new LineSplitter();
        Feed(splitter, "done\npartial");
        _ = ReadLines(splitter);

        // Act
        var first = splitter.TryReadRemainder(out var remainder);
        var second = splitter.TryReadRemainder(out _);

        // Assert
        Assert.True(first);
        Assert.Equal("partial", Encoding.UTF8.GetString(remainder.Span));
        Assert.False(second);
    }

    [Fact]
    public void Advance_MoreThanWritable_Throws()
    {
        // Arrange
        using var splitter = new LineSplitter();
        var writable = splitter.GetWriteMemory().Length;

        // Act
        var exception = Record.Exception(() => splitter.Advance(writable + 1));

        // Assert
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }

    private static void Feed(LineSplitter splitter, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text).AsSpan();
        while (!bytes.IsEmpty)
        {
            var memory = splitter.GetWriteMemory();
            var count = Math.Min(memory.Length, bytes.Length);
            bytes[..count].CopyTo(memory.Span);
            splitter.Advance(count);
            bytes = bytes[count..];
        }
    }

    private static List<string> ReadLines(LineSplitter splitter)
    {
        var lines = new List<string>();
        while (splitter.TryReadLine(out var line))
        {
            lines.Add(Encoding.UTF8.GetString(line.Span));
        }

        return lines;
    }
}
