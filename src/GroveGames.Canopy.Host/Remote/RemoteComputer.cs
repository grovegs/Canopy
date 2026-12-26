using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Remote;

// Another computer this one is paired with. Stays connected for as long as it can.
public sealed class RemoteComputer : IAsyncDisposable
{
    private static readonly TimeSpan s_firstDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_maxDelay = TimeSpan.FromSeconds(30);

    private readonly RemoteClient _client;
    private readonly RemotePeersFile _file;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeSource;
    private volatile RemotePeer _peer;
    private volatile RemoteComputerStatus _status;
    private Task _task;
    private bool _disposed;

    public string Fingerprint => _peer.Fingerprint;
    public string Name => _peer.Name;
    public RemoteComputerStatus Status => _status;

    // Comes from any thread.
    public event Action? Changed;

    internal RemoteComputer(RemotePeer peer, RemoteClient client, RemotePeersFile file, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _peer = peer;
        _client = client;
        _file = file;
        _timeProvider = timeProvider;
        _disposeSource = new CancellationTokenSource();
        _status = RemoteComputerStatus.Connecting;
        _task = Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _disposeSource.CancelAsync().ConfigureAwait(false);
        await _task.ConfigureAwait(false);
        _disposeSource.Dispose();
    }

    // Right after pairing there is a connection already.
    internal void Start(RemoteConnection? connection)
    {
        _task = RunAsync(connection, _disposeSource.Token);
    }

    private async Task RunAsync(RemoteConnection? connection, CancellationToken cancellationToken)
    {
        var delay = s_firstDelay;

        try
        {
            while (true)
            {
                if (connection is null)
                {
                    var result = await _client.ConnectAsync(_peer, cancellationToken).ConfigureAwait(false);

                    if (result.Status == RemoteConnectStatus.NotPaired)
                    {
                        SetStatus(RemoteComputerStatus.Removed);
                        return;
                    }

                    if (result.Connection is null)
                    {
                        SetStatus(RemoteComputerStatus.Offline);
                        await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
                        delay = delay * 2 < s_maxDelay ? delay * 2 : s_maxDelay;
                        continue;
                    }

                    connection = result.Connection;
                    Remember(connection.Name, result.Addresses);
                }

                delay = s_firstDelay;
                SetStatus(RemoteComputerStatus.Connected);
                await ReadAsync(connection, cancellationToken).ConfigureAwait(false);
                connection = null;
                SetStatus(RemoteComputerStatus.Connecting);
            }
        }
        catch (OperationCanceledException)
        {
            // Canopy is closing, or the user removed the computer.
        }
    }

    private static async Task ReadAsync(RemoteConnection connection, CancellationToken cancellationToken)
    {
        await using (connection)
        {
            while (!(await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false)).IsEmpty)
            {
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private void Remember(string name, ImmutableArray<string> addresses)
    {
        _peer = new RemotePeer(_peer.Fingerprint, name, _timeProvider.GetUtcNow(), addresses.IsEmpty ? _peer.Addresses : addresses);
        _file.Set(_peer);
    }

    private void SetStatus(RemoteComputerStatus status)
    {
        if (_status == status)
        {
            return;
        }

        _status = status;
        Changed?.Invoke();
    }
}
