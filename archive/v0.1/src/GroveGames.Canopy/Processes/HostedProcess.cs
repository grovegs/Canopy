using System.Diagnostics;
using System.Threading.Channels;

namespace GroveGames.Canopy.Processes;

/// <summary>
/// A started process whose output is pumped into bounded line channels. A full channel applies
/// back-pressure to the child process rather than dropping lines.
/// </summary>
internal sealed class HostedProcess : IHostedProcess
{
    private const int OutputChannelCapacity = 1024;
    private static readonly ReadOnlyMemory<byte> s_newLine = new byte[] { (byte)'\n' };

    private readonly Process _process;
    private readonly Channel<ReadOnlyMemory<byte>> _standardOutput;
    private readonly Channel<ReadOnlyMemory<byte>> _standardError;
    private readonly SemaphoreSlim _writeLock;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Task _outputPump;
    private readonly Task _errorPump;
    private readonly Task<int> _exited;
    private readonly int _id;
    private volatile int _disposed;

    public HostedProcess(Process process)
    {
        _process = process;
        _id = process.Id;
        _standardOutput = CreateLineChannel();
        _standardError = CreateLineChannel();
        _writeLock = new SemaphoreSlim(1, 1);
        _disposeSource = new CancellationTokenSource();
        _outputPump = PumpAsync(process.StandardOutput.BaseStream, _standardOutput.Writer, _disposeSource.Token);
        _errorPump = PumpAsync(process.StandardError.BaseStream, _standardError.Writer, _disposeSource.Token);
        _exited = WaitForExitAsync(process);
    }

    public int Id => _id;

    public ChannelReader<ReadOnlyMemory<byte>> StandardOutput => _standardOutput.Reader;

    public ChannelReader<ReadOnlyMemory<byte>> StandardError => _standardError.Reader;

    public Task<int> Exited => _exited;

    public async ValueTask WriteLineAsync(ReadOnlyMemory<byte> line, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var stream = _process.StandardInput.BaseStream;
            await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(s_newLine, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Kill()
    {
        if (_disposed == 0)
        {
            ProcessStartup.KillTree(_process);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        ProcessStartup.KillTree(_process);
        await _exited.ConfigureAwait(false);

        // Unblocks pumps whose reader stopped consuming.
        await _disposeSource.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(_outputPump, _errorPump).ConfigureAwait(false);

        _process.Dispose();
        _disposeSource.Dispose();
        _writeLock.Dispose();
    }

    private static Channel<ReadOnlyMemory<byte>> CreateLineChannel()
    {
        return Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(OutputChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true,
        });
    }

    private static async Task PumpAsync(Stream stream, ChannelWriter<ReadOnlyMemory<byte>> writer, CancellationToken cancellationToken)
    {
        using var splitter = new LineSplitter();
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(splitter.GetWriteMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                splitter.Advance(read);
                while (splitter.TryReadLine(out var line))
                {
                    await writer.WriteAsync(line, cancellationToken).ConfigureAwait(false);
                }
            }

            if (splitter.TryReadRemainder(out var remainder))
            {
                await writer.WriteAsync(remainder, cancellationToken).ConfigureAwait(false);
            }

            writer.TryComplete();
        }
        catch (OperationCanceledException)
        {
            writer.TryComplete();
        }
        catch (Exception exception)
        {
            writer.TryComplete(exception);
        }
    }

    private static async Task<int> WaitForExitAsync(Process process)
    {
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        return process.ExitCode;
    }
}
