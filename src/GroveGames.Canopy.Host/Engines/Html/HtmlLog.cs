using System.Text;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

// What the page writes to its console, for the agent. A page that never stops writing is cut off.
internal sealed class HtmlLog : IDisposable
{
    private const int MaxLines = 2000;

    private readonly string _path;
    private readonly Lock _lock;
    private StreamWriter? _writer;
    private int _lines;

    public HtmlLog(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _lock = new Lock();
    }

    public void Restart()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = new StreamWriter(PrivateFiles.Open(_path, FileMode.Create), Encoding.UTF8) { AutoFlush = true };
            _lines = 0;
        }
    }

    public void Write(string kind, string text)
    {
        lock (_lock)
        {
            if (_writer is null || _lines > MaxLines)
            {
                return;
            }

            _writer.WriteLine(++_lines > MaxLines ? "The rest is left out." : $"{kind}: {text}");
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
