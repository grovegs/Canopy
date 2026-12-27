using System.Text;
using Avalonia.Controls;
using BenchmarkDotNet.Attributes;
using GroveGames.Canopy.App.Chats;

namespace DotnetBenchmark;

// One more piece of a reply that is being written. It runs on the thread that also draws the game, which has 16.7 ms for a frame.
[MemoryDiagnoser]
public class ReplyBenchmarks
{
    private const int Pieces = 200;

    private readonly string[] _texts;
    private Window? _window;
    private MarkdownView? _view;
    private int _next;

    [Params("paragraphs", "code")]
    public string Content { get; set; } = string.Empty;

    public ReplyBenchmarks()
    {
        _texts = new string[Pieces];
    }

    [GlobalSetup]
    public void Setup()
    {
        var text = new StringBuilder(Content == "code" ? "```csharp\n" : string.Empty);

        for (var i = 0; i < 300; i++)
        {
            text.Append(Content == "code" ? $"    velocity.y = Mathf.Sqrt(2f * _gravity * _height{i});\n" : $"The **player** now jumps higher, see `Player{i}.cs`.\n\n");
        }

        for (var i = 0; i < Pieces; i++)
        {
            _texts[i] = text.Append(i % 8 == 7 ? "\n" : " word").ToString();
        }

        BenchmarkApplication.Run(Show);
    }

    [Benchmark]
    public void Append()
    {
        BenchmarkApplication.Run(ShowNext);
    }

    private void Show()
    {
        _view = new MarkdownView();
        _window = new Window { Width = 600, Height = 800, Content = new ScrollViewer { Content = _view } };
        _window.Show();
        _view.SetText(_texts[0]);
        _window.UpdateLayout();
    }

    private void ShowNext()
    {
        // Starting over is part of the average, but only once in 200.
        _next = (_next + 1) % Pieces;
        _view!.SetText(_texts[_next]);
        _window!.UpdateLayout();
    }
}
