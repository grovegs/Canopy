using System.Text;
using BenchmarkDotNet.Attributes;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Projects;

namespace DotnetBenchmark;

// A frame of an HTML game, from the message of the browser to the JPEG.
[MemoryDiagnoser]
public class BrowserFrameBenchmarks
{
    private readonly byte[] _message;
    private readonly HtmlPage _page;

    public BrowserFrameBenchmarks()
    {
        var frame = new byte[300_000];
        new Random(1).NextBytes(frame);
        _message = Encoding.UTF8.GetBytes($$"""{"method":"Page.screencastFrame","params":{"data":"{{Convert.ToBase64String(frame)}}","metadata":{"offsetTop":0,"timestamp":1.5},"sessionId":7},"sessionId":"A"}""");
        _page = new HtmlPage("/game/index.html", new Project("/game", Path.GetTempPath()), TimeProvider.System);
    }

    [Benchmark]
    public void Receive()
    {
        _page.OnMessage(BrowserMessage.Parse(_message));
    }
}
