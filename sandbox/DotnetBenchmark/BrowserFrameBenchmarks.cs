using BenchmarkDotNet.Attributes;
using GroveGames.Canopy.Host.Video;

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
        _source = new byte[Width * Height * 4];
        new Random(1).NextBytes(_source);
        _picture = [];
    }

    [Benchmark]
    public int Convert()
    {
        return Nv12Picture.FromBgra(_source, Width, Height, ref _picture);
    }
}
