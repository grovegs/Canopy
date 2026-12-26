using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace GroveGames.RemoteDev.Relay;

/// <summary>Fans events out to every connected phone/browser and keeps a short history for reconnects.</summary>
public sealed class Broadcaster(IOptions<RelayOptions> options)
{
    private readonly Lock _lock = new();
    private readonly List<RelayClient> _clients = [];
    private readonly Queue<byte[]> _history = new();
    private readonly int _historyLimit = Math.Max(0, options.Value.HistoryLimit);

    public RelayClient Add(WebSocket socket)
    {
        var client = new RelayClient(socket);
        lock (_lock)
        {
            foreach (var payload in _history)
            {
                client.TryEnqueue(payload);
            }
            _clients.Add(client);
        }
        return client;
    }

    public void Remove(RelayClient client)
    {
        lock (_lock)
        {
            _clients.Remove(client);
        }
        client.Complete();
    }

    public void Publish(byte[] payload, bool keepInHistory = true)
    {
        lock (_lock)
        {
            if (keepInHistory && _historyLimit > 0)
            {
                _history.Enqueue(payload);
                while (_history.Count > _historyLimit)
                {
                    _history.Dequeue();
                }
            }

            foreach (var client in _clients)
            {
                client.TryEnqueue(payload);
            }
        }
    }
}

/// <summary>One connection. A WebSocket allows a single sender at a time, so sends go through a channel.</summary>
public sealed class RelayClient
{
    private readonly WebSocket _socket;
    private readonly Channel<byte[]> _outbound = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(2048) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public RelayClient(WebSocket socket)
    {
        _socket = socket;
        SendLoop = Task.Run(RunSendLoopAsync);
    }

    public Task SendLoop { get; }

    public void TryEnqueue(byte[] payload) => _outbound.Writer.TryWrite(payload);

    public void Complete() => _outbound.Writer.TryComplete();

    private async Task RunSendLoopAsync()
    {
        try
        {
            await foreach (var payload in _outbound.Reader.ReadAllAsync())
            {
                if (_socket.State != WebSocketState.Open)
                {
                    break;
                }
                await _socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException)
        {
            // Phone went away; the receive loop cleans up.
        }
    }
}
