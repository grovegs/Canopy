using System.Text;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines;

// What the game writes, for the agent. A game that never stops writing is cut off.
internal sealed class GameLog : IDisposable
{
    private const int MaxLines = 2000;

    private readonly string _path;
    private readonly Lock _lock;
    private StreamWriter? _writer;
    private int _lines;

    public GameLog(string path)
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
        Write($"{kind}: {text}");
    }

    public void Write(string line)
    {
        lock (_lock)
        {
            if (_writer is null || _lines > MaxLines)
            {
                return;
            }

            _writer.WriteLine(++_lines > MaxLines ? "The rest is left out." : line);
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
