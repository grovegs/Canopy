using System.Buffers;

namespace GroveGames.Canopy.Processes;

/// <summary>
/// Splits a byte stream into lines using one pooled buffer. Lines are returned without
/// <c>\n</c> or a trailing <c>\r</c>; each returned line is its own copy.
/// </summary>
internal sealed class LineSplitter : IDisposable
{
    private const int InitialBufferSize = 16 * 1024;
    private const int MinimumReadSize = 4 * 1024;

    private byte[] _buffer;
    private int _start;
    private int _end;
    private int _searched;
    private bool _disposed;

    public LineSplitter()
    {
        _buffer = ArrayPool<byte>.Shared.Rent(InitialBufferSize);
    }

    /// <summary>Free space to read into, at least 4 KB. Compacts or grows the buffer as needed.</summary>
    public Memory<byte> GetWriteMemory()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_buffer.Length - _end < MinimumReadSize)
        {
            var pending = _end - _start;
            if (_start > 0 && _buffer.Length - pending >= MinimumReadSize)
            {
                _buffer.AsSpan(_start, pending).CopyTo(_buffer);
            }
            else
            {
                var larger = ArrayPool<byte>.Shared.Rent(_buffer.Length * 2);
                _buffer.AsSpan(_start, pending).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(_buffer);
                _buffer = larger;
            }

            _start = 0;
            _end = pending;
        }

        return _buffer.AsMemory(_end);
    }

    /// <summary>Marks <paramref name="count"/> bytes written into <see cref="GetWriteMemory"/>.</summary>
    public void Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _buffer.Length - _end);
        _end += count;
    }

    /// <summary>Returns the next complete line, if there is one.</summary>
    public bool TryReadLine(out ReadOnlyMemory<byte> line)
    {
        var unsearched = _buffer.AsSpan(_start + _searched, _end - _start - _searched);
        var index = unsearched.IndexOf((byte)'\n');
        if (index < 0)
        {
            _searched = _end - _start;
            line = default;
            return false;
        }

        var length = _searched + index;
        line = CopyLine(_buffer.AsSpan(_start, length));
        _start += length + 1;
        _searched = 0;

        if (_start == _end)
        {
            _start = 0;
            _end = 0;
        }

        return true;
    }

    /// <summary>Returns bytes left after the last newline, for streams that don't end with one.</summary>
    public bool TryReadRemainder(out ReadOnlyMemory<byte> line)
    {
        if (_start == _end)
        {
            line = default;
            return false;
        }

        line = CopyLine(_buffer.AsSpan(_start, _end - _start));
        _start = 0;
        _end = 0;
        _searched = 0;
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = Array.Empty<byte>();
    }

    private static byte[] CopyLine(ReadOnlySpan<byte> line)
    {
        if (!line.IsEmpty && line[^1] == (byte)'\r')
        {
            line = line[..^1];
        }

        return line.ToArray();
    }
}
