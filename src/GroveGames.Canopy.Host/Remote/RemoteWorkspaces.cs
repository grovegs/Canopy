using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

// The tabs of another computer. They stay as they were while the connection is lost, and catch up when it is back.
public sealed class RemoteWorkspaces : IWorkspaces
{
    private const int MaxOutgoing = 256;

    private readonly SynchronizationContext _context;
    private readonly List<RemoteWorkspace> _all;
    private readonly ConcurrentDictionary<ulong, RemoteWorkspace> _byId;
    private readonly Dictionary<int, TaskCompletionSource<RemoteReply?>> _requests;
    private ImmutableArray<RecentProject> _recent;
    private ImmutableArray<GameSize> _sizes;
    private volatile Channel<RemoteOutgoing>? _outgoing;
    private volatile RemoteConnection? _connection;
    private int _lastRequest;
    private bool _isLoaded;

    public IReadOnlyList<IWorkspace> All => _all;
    public ImmutableArray<RecentProject> Recent => _recent;
    public ImmutableArray<GameSize> Sizes => _sizes;

    // Whether the tabs are what the other computer has right now.
    public bool IsLoaded => _isLoaded;

    public event Action? Changed;

    internal RemoteWorkspaces(SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
        _all = [];
        _byId = new ConcurrentDictionary<ulong, RemoteWorkspace>();
        _requests = [];
        _recent = [];
        _sizes = [];
    }

    public async Task<WorkspaceOpenResult> OpenAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return ToResult(await RequestAsync(RemoteCommandKind.Open, 0, directory));
    }

    public async Task<WorkspaceOpenResult> OpenCopyAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return ToResult(await RequestAsync(RemoteCommandKind.OpenCopy, 0, directory));
    }

    public void AddSize(GameSize size)
    {
        Send(RemoteCommandKind.AddSize, 0, size.ToString(), 0);
    }

    public void RemoveSize(GameSize size)
    {
        Send(RemoteCommandKind.RemoveSize, 0, size.ToString(), 0);
    }

    public async Task<bool> CloseAsync(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return await RequestAsync(RemoteCommandKind.Close, workspace.Info.Id, string.Empty) is { IsDone: true };
    }

    // Returns when the connection is over.
    internal async Task RunAsync(RemoteConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var outgoing = Channel.CreateBounded<RemoteOutgoing>(new BoundedChannelOptions(MaxOutgoing) { SingleReader = true });
        _connection = connection;
        _outgoing = outgoing;
        var sending = SendAsync(connection, outgoing.Reader);

        try
        {
            await ReadAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            // The other Canopy speaks another version of the protocol.
        }
        finally
        {
            _outgoing = null;
            _connection = null;
            outgoing.Writer.TryComplete();
            await connection.DisposeAsync().ConfigureAwait(false);
            _context.Post(static workspaces => ((RemoteWorkspaces)workspaces!).Lose(), this);
        }

        await sending.ConfigureAwait(false);
    }

    internal void Send(RemoteCommandKind kind, ulong tab, string text, int number)
    {
        Send(new RemoteCommand(kind, tab, 0, text, number));
    }

    // Returns null when the connection is or gets lost.
    internal Task<RemoteReply?> RequestAsync(RemoteCommandKind kind, ulong tab, string text)
    {
        if (!_isLoaded)
        {
            return Task.FromResult<RemoteReply?>(null);
        }

        var source = new TaskCompletionSource<RemoteReply?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests.Add(++_lastRequest, source);
        Send(new RemoteCommand(kind, tab, _lastRequest, text, 0));
        return source.Task;
    }

    internal void Send(RemoteInput input)
    {
        Send(new RemoteOutgoing(input), input.CanBeSkipped);
    }

    private static WorkspaceOpenResult ToResult(RemoteReply? reply)
    {
        return reply is null ? default : new WorkspaceOpenResult(reply.Status, reply.Tab);
    }

    private void Send(RemoteCommand command)
    {
        Send(new RemoteOutgoing(RemoteMessage.Create(RemoteMessageKind.Command, command, RemoteJsonContext.Default.RemoteCommand)), false);
    }

    private void Send(RemoteOutgoing outgoing, bool canBeSkipped)
    {
        if (_outgoing is { } channel && !channel.Writer.TryWrite(outgoing) && !canBeSkipped && _connection is { } connection)
        {
            // It does not take anything any more. A new connection starts over.
            _ = connection.DisposeAsync().AsTask();
        }
    }

    private static async Task SendAsync(RemoteConnection connection, ChannelReader<RemoteOutgoing> outgoing)
    {
        var buffer = new byte[RemoteInput.MaxSize];

        try
        {
            while (await outgoing.WaitToReadAsync().ConfigureAwait(false))
            {
                while (outgoing.TryRead(out var next))
                {
                    var message = next.Command is { } command ? command.AsMemory() : buffer.AsMemory(0, next.Input.Write(buffer));
                    await connection.SendAsync(message, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The reader notices it too.
        }
    }

    private async Task ReadAsync(RemoteConnection connection, CancellationToken cancellationToken)
    {
        while (true)
        {
            var message = await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false);

            if (message.IsEmpty)
            {
                return;
            }

            switch ((RemoteMessageKind)message.Span[0])
            {
                case RemoteMessageKind.Frame when message.Length > RemoteMessage.FrameHeaderSize:
                    ReceiveFrame(message.Span);
                    break;
                case RemoteMessageKind.Tabs:
                    var tabs = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteTabs);
                    _context.Post(_ => ShowTabs(connection, tabs), null);
                    break;
                case RemoteMessageKind.State:
                    var state = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteState);
                    _context.Post(_ => ShowState(state), null);
                    break;
                case RemoteMessageKind.Chat:
                    var chat = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteChat);
                    _context.Post(_ => ShowChat(chat), null);
                    break;
                case RemoteMessageKind.Reply:
                    var reply = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteReply);
                    _context.Post(_ => Complete(reply), null);
                    break;
            }
        }
    }

    private void ReceiveFrame(ReadOnlySpan<byte> message)
    {
        var tab = RemoteMessage.ReadFrameTab(message);
        Send(RemoteInput.Simple(RemoteInputKind.Received, tab));

        if (_byId.TryGetValue(tab, out var workspace))
        {
            workspace.Game.Receive(message[RemoteMessage.FrameHeaderSize..]);
        }
    }

    private void ShowTabs(RemoteConnection connection, RemoteTabs tabs)
    {
        if (_connection != connection)
        {
            return;
        }

        var isBack = !_isLoaded;
        var known = _all.ToArray();
        _isLoaded = true;
        _recent = tabs.Recent;
        _sizes = tabs.Sizes;
        _all.Clear();
        _byId.Clear();

        foreach (var info in tabs.Tabs)
        {
            var workspace = Array.Find(known, workspace => workspace.Info.Id == info.Id);
            var isNew = workspace is null;
            workspace ??= new RemoteWorkspace(this, info);
            _all.Add(workspace);
            _byId[info.Id] = workspace;

            if (isBack && !isNew)
            {
                workspace.Resume();
            }
        }

        Changed?.Invoke();
    }

    private void ShowState(RemoteState message)
    {
        if (message.State is { } state && _byId.TryGetValue(message.Tab, out var workspace))
        {
            workspace.Show(state);
        }
    }

    private void ShowChat(RemoteChat chat)
    {
        if (_byId.TryGetValue(chat.Tab, out var workspace))
        {
            workspace.Show(chat);
        }
    }

    private void Complete(RemoteReply reply)
    {
        if (_requests.Remove(reply.Request, out var source))
        {
            source.SetResult(reply);
        }
    }

    private void Lose()
    {
        _isLoaded = false;

        foreach (var source in _requests.Values)
        {
            source.SetResult(null);
        }

        _requests.Clear();
        Changed?.Invoke();
    }
}
