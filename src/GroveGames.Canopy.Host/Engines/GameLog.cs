using System.Runtime.InteropServices;
using System.Text;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines;

// What the game writes, for the agent, who pays for every line. A line that repeats, often once per frame, is written ten times.
// After the limit only errors go on.
internal sealed class GameLog : IDisposable
{
    private const int MaxLines = 500;
    private const int MaxErrors = 100;
    private const int MaxRepeats = 10;
    private const int MaxShownErrors = 20;

    private readonly string _path;
    private readonly Lock _lock;
    private readonly Dictionary<string, int> _counts;
    private StreamWriter? _writer;
    private int _lines;
    private bool _isKept;

    public GameLog(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _lock = new Lock();
        _counts = [];
    }

    // What is wrong with the game, for the user. Empty when nothing is.
    public static string ReadErrors(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (!File.Exists(path))
        {
            return string.Empty;
        }

        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var errors = new List<string>();
        var isKept = false;

        while (errors.Count < MaxShownErrors && reader.ReadLine() is { } line)
        {
            isKept = line.Length > 0 && char.IsWhiteSpace(line[0]) ? isKept : IsError(line) && !errors.Contains(line);

            if (isKept)
            {
                errors.Add(line);
            }
        }

        return string.Join('\n', errors);
    }

    public void Restart()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = new StreamWriter(PrivateFiles.Open(_path, FileMode.Create), Encoding.UTF8) { AutoFlush = true };
            _counts.Clear();
            _lines = 0;
            _isKept = false;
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
            if (_writer is null || _lines >= MaxLines + MaxErrors)
            {
                return;
            }

            // An indented line belongs to the one before it.
            var isDetail = line.Length == 0 || char.IsWhiteSpace(line[0]);

            if (!isDetail)
            {
                var count = _lines < MaxLines || IsError(line) ? Count(line) : int.MaxValue;
                _isKept = count <= MaxRepeats;

                if (count == MaxRepeats + 1)
                {
                    _writer.WriteLine($"Repeats, so it is left out from here on: {line}");
                }
            }

            if (!_isKept)
            {
                return;
            }

            _writer.WriteLine(line);

            if (++_lines == MaxLines)
            {
                _writer.WriteLine("From here on only errors.");
            }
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

    private static bool IsError(string line)
    {
        return line.Contains("error", StringComparison.OrdinalIgnoreCase) || line.Contains("exception", StringComparison.OrdinalIgnoreCase);
    }

    private int Count(string line)
    {
        ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(_counts, line, out _);
        return ++count;
    }
}
