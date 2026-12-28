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
    private readonly RemoteWorkspaces _workspaces;
    private volatile RemotePeer _peer;
    private volatile RemoteComputerStatus _status;
    private volatile RemoteConnection? _connection;
    private volatile TaskCompletionSource _retry;
    private Task _task;
    private bool _disposed;

    public string Fingerprint => _peer.Fingerprint;
    public string Name => _peer.Name;
    public RemoteComputerStatus Status => _status;
    public RemoteWorkspaces Workspaces => _workspaces;

    // Comes from any thread.
    public event Action? Changed;

    internal RemoteComputer(RemotePeer peer, RemoteClient client, RemotePeersFile file, SynchronizationContext context, TimeProvider timeProvider)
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
        _workspaces = new RemoteWorkspaces(context);
        _workspaces.AddressesChanged += addresses => Remember(_peer.Name, addresses);
        _status = RemoteComputerStatus.Connecting;
        _retry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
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

    // For a phone that was asleep. Its connection may be dead without a sign, and waiting for the next attempt would take long.
    public void Reconnect()
    {
        _retry.TrySetResult();
        _ = _connection?.DisposeAsync().AsTask();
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
                        await WaitAsync(delay, cancellationToken).ConfigureAwait(false);
                        delay = delay * 2 < s_maxDelay ? delay * 2 : s_maxDelay;
                        continue;
                    }

                    connection = result.Connection;
                    Remember(connection.Name, result.Addresses);
                }

                delay = s_firstDelay;
                SetStatus(RemoteComputerStatus.Connected);
                _connection = connection;
                await _workspaces.RunAsync(connection, cancellationToken).ConfigureAwait(false);
                _connection = null;
                cancellationToken.ThrowIfCancellationRequested();
                connection = null;
                SetStatus(RemoteComputerStatus.Connecting);
            }
        }
        catch (OperationCanceledException)
        {
            // Canopy is closing, or the user removed the computer.
        }
    }

    private async Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        var retry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _retry = retry;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(Task.Delay(delay, _timeProvider, stop.Token), retry.Task).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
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
