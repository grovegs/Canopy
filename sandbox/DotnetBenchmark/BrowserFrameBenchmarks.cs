using BenchmarkDotNet.Attributes;
using GroveGames.Canopy.Host.Engines.Html;

namespace DotnetBenchmark;

[MemoryDiagnoser]
public class BrowserFrameBenchmarks
{
    private const int Width = 1178;
    private const int Height = 2556;

    private readonly byte[] _source;
    private byte[] _picture;

    public BrowserFrameBenchmarks()
    {
        _source = new byte[HtmlPicture.GetLength(Width, Height)];
        new Random(1).NextBytes(_source);
        _picture = [];
    }

    [Benchmark]
    public int Convert()
    {
        return HtmlPicture.Convert(_source, Width, Height, isPlanar: true, isBt709: true, ref _picture);
    }
}
