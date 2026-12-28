using System.Text;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class ReceivedFile : IAsyncDisposable
{
    public const long MaxLength = 100 * 1024 * 1024;
    private const int MaxNameLength = 100;

    private readonly string _path;
    private readonly FileStream _stream;
    private bool _isBroken;
    private bool _isComplete;
    private bool _disposed;

    public ReceivedFile(string directory, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(name);

        var folder = Path.Combine(directory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, CleanName(name));
        _stream = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 0, useAsync: true);
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (_isBroken || _disposed)
        {
            return;
        }

        if (_stream.Length + data.Length > MaxLength)
        {
            _isBroken = true;
            return;
        }

        try
        {
            await _stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            _isBroken = true;
        }
    }

    public async Task<string?> CompleteAsync(long length)
    {
        _isComplete = !_isBroken && !_disposed && _stream.Length == length;
        await DisposeAsync().ConfigureAwait(false);
        return _isComplete ? _path : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _stream.DisposeAsync().ConfigureAwait(false);

        if (!_isComplete)
        {
            Directory.Delete(Path.GetDirectoryName(_path)!, recursive: true);
        }
    }

    internal static string CleanName(string name)
    {
        var start = name.AsSpan().LastIndexOfAny('/', '\\') + 1;
        var clean = new StringBuilder();

        foreach (var letter in name.AsSpan(start))
        {
            clean.Append(char.IsControl(letter) || "<>:\"|?*".Contains(letter) ? '_' : letter);
        }

        var result = clean.ToString().Trim(' ', '.');

        if (result.Length > MaxNameLength)
        {
            result = result[^MaxNameLength..].TrimStart(' ', '.');
        }

        return result.Length == 0 ? "file" : result;
    }
}
