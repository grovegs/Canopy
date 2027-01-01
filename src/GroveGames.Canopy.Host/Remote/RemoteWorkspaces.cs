using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

public sealed class RemoteWorkspaces : IWorkspaces
{
    private const int MaxOutgoing = 256;

    private const int FilePartSize = 64 * 1024;

    private readonly SynchronizationContext _context;
    private readonly List<RemoteWorkspace> _all;
    private readonly ConcurrentDictionary<ulong, RemoteWorkspace> _byId;
    private readonly HashSet<ulong> _closing;
    private readonly Dictionary<int, TaskCompletionSource<RemoteReply?>> _requests;
    private ImmutableArray<RecentProject> _recent;
    private ImmutableArray<GameSize> _sizes;
    private volatile Channel<RemoteOutgoing>? _outgoing;
    private volatile RemoteConnection? _connection;
    private int _lastRequest;
    private int _lastFile;
    private bool _isLoaded;
    private bool _isKnown;

    public IReadOnlyList<IWorkspace> All => _all;
    public ImmutableArray<RecentProject> Recent => _recent;
    public ImmutableArray<GameSize> Sizes => _sizes;

    public bool IsLoaded => _isLoaded;
    public bool IsKnown => _isKnown;

    public event Action? Changed;

    internal event Action<ImmutableArray<string>>? AddressesChanged;

    internal RemoteWorkspaces(SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
        _all = [];
        _byId = new ConcurrentDictionary<ulong, RemoteWorkspace>();
        _closing = [];
        _requests = [];
        _recent = [];
        _sizes = [];
    }

    public async Task<WorkspaceOpenResult> OpenAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return ToResult(await RequestAsync(RemoteCommandKind.Open, 0, directory));
    }

    public async Task<WorkspaceOpenResult> ReopenAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        return ToResult(await RequestAsync(RemoteCommandKind.Reopen, 0, tabId));
    }

    public async Task<bool> DeleteAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        return await RequestAsync(RemoteCommandKind.Delete, 0, tabId) is { IsDone: true };
    }

    public async Task<string> DescribeWorkAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        return (await RequestAsync(RemoteCommandKind.DescribeWork, 0, tabId))?.Text ?? string.Empty;
    }

    public async Task<bool> RemoveFromListAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return await RequestAsync(RemoteCommandKind.RemoveFromList, 0, directory) is { IsDone: true };
    }

    public async Task<string?> CreateRepositoryAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return await RequestAsync(RemoteCommandKind.CreateRepository, 0, directory) is { IsDone: true } reply ? reply.Text : null;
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

        var request = RequestAsync(RemoteCommandKind.Close, workspace.Info.Id, string.Empty);
        _closing.Add(workspace.Info.Id);
        Changed?.Invoke();

        if (await request is { IsDone: true })
        {
            return true;
        }

        _closing.Remove(workspace.Info.Id);
        Changed?.Invoke();
        return false;
    }

    public bool IsClosing(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return _closing.Contains(workspace.Info.Id);
    }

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
        Send(new RemoteCommand(kind, tab, 0, text, number, []));
    }

    internal Task<RemoteReply?> RequestAsync(RemoteCommandKind kind, ulong tab, string text, int number = 0, ImmutableArray<string> files = default)
    {
        if (!_isLoaded)
        {
            return Task.FromResult<RemoteReply?>(null);
        }

        var source = new TaskCompletionSource<RemoteReply?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests.Add(++_lastRequest, source);
        Send(new RemoteCommand(kind, tab, _lastRequest, text, number, files));
        return source.Task;
    }

    internal async Task<string?> SendFileAsync(ulong tab, string path, CancellationToken cancellationToken)
    {
        var id = ++_lastFile;
        var buffer = ArrayPool<byte>.Shared.Rent(RemoteMessage.FileHeaderSize + FilePartSize);

        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0, useAsync: true);

            if (file.Length > ReceivedFile.MaxLength || await RequestAsync(RemoteCommandKind.BeginFile, tab, Path.GetFileName(path), id) is not { IsDone: true } || _connection is not { } connection)
            {
                return null;
            }

            RemoteMessage.WriteFileHeader(buffer, id);
            var length = 0L;

            while (await file.ReadAsync(buffer.AsMemory(RemoteMessage.FileHeaderSize, FilePartSize), cancellationToken) is > 0 and var read)
            {
                await connection.SendAsync(buffer.AsMemory(0, RemoteMessage.FileHeaderSize + read), cancellationToken);
                length += read;
            }

            var reply = await RequestAsync(RemoteCommandKind.EndFile, tab, length.ToString(CultureInfo.InvariantCulture), id);
            return reply?.Path;
        }
        catch (OperationCanceledException)
        {
            Send(RemoteCommandKind.DropFile, tab, string.Empty, id);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Send(RemoteCommandKind.DropFile, tab, string.Empty, id);
            return null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    internal void Send(RemoteInput input)
    {
        Send(new RemoteOutgoing(input), input.CanBeSkipped);
    }

    private static WorkspaceOpenResult ToResult(RemoteReply? reply)
    {
        return reply is null ? default : new WorkspaceOpenResult(reply.Status, reply.Tab, reply.Text, reply.CanCreateRepository);
    }

    private void Send(RemoteCommand command)
    {
        Send(new RemoteOutgoing(RemoteMessage.Create(RemoteMessageKind.Command, command, RemoteJsonContext.Default.RemoteCommand)), false);
    }

    private void Send(RemoteOutgoing outgoing, bool canBeSkipped)
    {
        if (_outgoing is { } channel && !channel.Writer.TryWrite(outgoing) && !canBeSkipped && _connection is { } connection)
        {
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
                    ReceiveOldFrame(message.Span);
                    break;
                case RemoteMessageKind.Video when message.Length > RemoteMessage.FrameHeaderSize:
                    ReceiveVideo(message.Span);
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
                case RemoteMessageKind.Addresses:
                    AddressesChanged?.Invoke(RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteAddresses).Addresses);
                    break;
                case RemoteMessageKind.Reply:
                    var reply = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteReply);
                    _context.Post(_ => Complete(reply), null);
                    break;
            }
        }
    }

    private void ReceiveVideo(ReadOnlySpan<byte> message)
    {
        var tab = RemoteMessage.ReadFrameTab(message);
        Send(RemoteInput.Simple(RemoteInputKind.Received, tab));

        if (_byId.TryGetValue(tab, out var workspace))
        {
            workspace.Game.ReceiveVideo(message[RemoteMessage.FrameHeaderSize..]);
        }
    }

    private void ReceiveOldFrame(ReadOnlySpan<byte> message)
    {
        if (_byId.TryGetValue(RemoteMessage.ReadFrameTab(message), out var workspace))
        {
            _context.Post(static workspace => ((RemoteWorkspace)workspace!).ShowOld(), workspace);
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
        _isKnown = true;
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

        _closing.RemoveWhere(id => !_byId.ContainsKey(id));

        foreach (var closed in known.Except(_all))
        {
            ((RemoteWorkspace)closed).Game.Release();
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

        foreach (var workspace in _all)
        {
            workspace.Game.Release();
        }

        foreach (var source in _requests.Values)
        {
            source.SetResult(null);
        }

        _requests.Clear();
        Changed?.Invoke();
    }
}
