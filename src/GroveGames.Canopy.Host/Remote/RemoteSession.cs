using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

public sealed class RemoteSession
{
    private const int MaxFiles = 16;

    private readonly RemoteConnection _connection;
    private readonly LocalWorkspaces _workspaces;
    private readonly SynchronizationContext _context;
    private readonly Channel<bool> _signal;
    private readonly ConcurrentDictionary<ulong, SharedTab> _tabs;
    private readonly ConcurrentDictionary<int, ReceivedFile> _files;
    private readonly List<byte[]> _replies;
    private readonly Action _changed;
    private readonly Action _frameReady;
    private volatile bool _hasNews;
    private bool _areTabsNew;
    private bool _isOver;
    private byte[] _frame;

    private RemoteSession(RemoteConnection connection, LocalWorkspaces workspaces, SynchronizationContext context)
    {
        _connection = connection;
        _workspaces = workspaces;
        _context = context;
        _signal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        _tabs = new ConcurrentDictionary<ulong, SharedTab>();
        _files = new ConcurrentDictionary<int, ReceivedFile>();
        _replies = [];
        _changed = OnChanged;
        _frameReady = OnFrameReady;
        _areTabsNew = true;
        _frame = [];
    }

    public static async Task RunAsync(RemoteConnection connection, LocalWorkspaces workspaces, SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(context);

        var session = new RemoteSession(connection, workspaces, context);
        await context.InvokeAsync(session.Open).ConfigureAwait(false);
        var sending = session.SendAsync();

        try
        {
            await session.ReadAsync().ConfigureAwait(false);
        }
        catch (JsonException)
        {
        }
        finally
        {
            session._signal.Writer.TryComplete();
            await connection.DisposeAsync().ConfigureAwait(false);
            await context.InvokeAsync(session.Close).ConfigureAwait(false);

            foreach (var file in session._files.Values)
            {
                await file.DisposeAsync().ConfigureAwait(false);
            }
        }

        await sending.ConfigureAwait(false);
    }

    private bool Open()
    {
        _workspaces.Changed += OnTabsChanged;
        OnTabsChanged();
        return true;
    }

    private bool Close()
    {
        _isOver = true;
        _workspaces.Changed -= OnTabsChanged;

        foreach (var tab in _tabs.Values)
        {
            tab.Dispose();
        }

        _tabs.Clear();
        return true;
    }

    private async Task SendAsync()
    {
        var header = new byte[RemoteMessage.FrameHeaderSize];

        try
        {
            while (await _signal.Reader.WaitToReadAsync().ConfigureAwait(false))
            {
                _signal.Reader.TryRead(out _);

                if (_hasNews)
                {
                    _hasNews = false;

                    foreach (var message in await _context.InvokeAsync(Collect).ConfigureAwait(false))
                    {
                        await _connection.SendAsync(message, CancellationToken.None).ConfigureAwait(false);
                    }
                }

                foreach (var (id, tab) in _tabs)
                {
                    while (tab.TryTakeVideo(ref _frame, out var length))
                    {
                        RemoteMessage.WriteFrameHeader(header, RemoteMessageKind.Video, id);
                        await _connection.SendAsync(header, _frame.AsMemory(0, length), CancellationToken.None).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }
    }

    private List<byte[]> Collect()
    {
        var messages = new List<byte[]>();

        if (_areTabsNew)
        {
            _areTabsNew = false;
            var tabs = new RemoteTabs([.. _workspaces.All.Select(static workspace => workspace.Info)], _workspaces.Recent, _workspaces.Sizes);
            messages.Add(RemoteMessage.Create(RemoteMessageKind.Tabs, tabs, RemoteJsonContext.Default.RemoteTabs));
        }

        foreach (var tab in _tabs.Values)
        {
            tab.Collect(messages);
        }

        messages.AddRange(_replies);
        _replies.Clear();
        return messages;
    }

    private async Task ReadAsync()
    {
        while (true)
        {
            var message = await _connection.ReceiveAsync(CancellationToken.None).ConfigureAwait(false);

            if (message.IsEmpty)
            {
                return;
            }

            switch ((RemoteMessageKind)message.Span[0])
            {
                case RemoteMessageKind.Input:
                    Play(message.Span);
                    break;
                case RemoteMessageKind.File when message.Length > RemoteMessage.FileHeaderSize:
                    if (_files.TryGetValue(RemoteMessage.ReadFile(message.Span), out var file))
                    {
                        await file.WriteAsync(message[RemoteMessage.FileHeaderSize..], CancellationToken.None).ConfigureAwait(false);
                    }

                    break;
                case RemoteMessageKind.Command:
                    var command = RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteCommand);

                    await _context.InvokeAsync(() => HandleAsync(command)).ConfigureAwait(false);
                    break;
                default:
                    return;
            }
        }
    }

    private void Play(ReadOnlySpan<byte> message)
    {
        if (!RemoteInput.TryRead(message, out var input) || !_tabs.TryGetValue(input.Tab, out var tab) || tab.Game is not { } game)
        {
            return;
        }

        switch (input.Kind)
        {
            case RemoteInputKind.Watch:
                game.SetPaused(false);
                break;
            case RemoteInputKind.Leave:
                game.SetPaused(true);
                break;
            case RemoteInputKind.Received:
                tab.OnFrameReceived();
                break;
            case RemoteInputKind.Restart:
                tab.RestartVideo();
                break;
            case RemoteInputKind.Resize:
                game.SetView((int)input.X, (int)input.Y, input.Scale);
                break;
            case RemoteInputKind.Pointer:
                game.SendPointer(input.Phase, input.Button, input.X, input.Y);
                break;
            case RemoteInputKind.Scroll:
                game.SendScroll(input.X, input.Y);
                break;
            case RemoteInputKind.Key:
                game.SendKey(input.Usage, input.Text, input.IsPressed);
                break;
            case RemoteInputKind.Reset:
                game.ResetInput();
                break;
        }
    }

    private async Task HandleAsync(RemoteCommand command)
    {
        RemoteReply reply;

        try
        {
            reply = await DoAsync(command);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            reply = CreateReply(command, false);
        }

        if (command.Request != 0 && !_isOver)
        {
            _replies.Add(RemoteMessage.Create(RemoteMessageKind.Reply, reply, RemoteJsonContext.Default.RemoteReply));
            OnChanged();
        }
    }

    private async Task<RemoteReply> DoAsync(RemoteCommand command)
    {
        if (command.Kind is RemoteCommandKind.Open or RemoteCommandKind.OpenCopy)
        {
            if (!_workspaces.Recent.Any(project => project.Directory == command.Text))
            {
                return CreateReply(command, false);
            }

            var result = await _workspaces.OpenAsync(command.Text);
            return new RemoteReply(command.Request, true, result.Status, result.Id, [], null, null, text: result.Reason, canCreateRepository: result.CanCreateRepository);
        }

        switch (command.Kind)
        {
            case RemoteCommandKind.Reopen:
                var reopened = await _workspaces.ReopenAsync(command.Text);
                return new RemoteReply(command.Request, true, reopened.Status, reopened.Id, [], null, null, text: reopened.Reason);
            case RemoteCommandKind.Delete:
                return CreateReply(command, await _workspaces.DeleteAsync(command.Text));
            case RemoteCommandKind.RemoveFromList:
                return CreateReply(command, await _workspaces.RemoveFromListAsync(command.Text));
            case RemoteCommandKind.CreateRepository when _workspaces.Recent.Any(project => project.Directory == command.Text):
                return new RemoteReply(command.Request, true, default, 0, [], null, null, text: await _workspaces.CreateRepositoryAsync(command.Text) ?? string.Empty);
            case RemoteCommandKind.DescribeWork:
                return new RemoteReply(command.Request, true, default, 0, [], null, null, text: await _workspaces.DescribeWorkAsync(command.Text));
        }

        if (command.Kind is RemoteCommandKind.AddSize or RemoteCommandKind.RemoveSize)
        {
            if (!GameSize.TryParse(command.Text, out var listed))
            {
                return CreateReply(command, false);
            }

            if (command.Kind == RemoteCommandKind.AddSize)
            {
                _workspaces.AddSize(listed);
            }
            else
            {
                _workspaces.RemoveSize(listed);
            }

            return CreateReply(command, true);
        }

        if (!_tabs.TryGetValue(command.Tab, out var tab))
        {
            return CreateReply(command, false);
        }

        var workspace = tab.Workspace;

        switch (command.Kind)
        {
            case RemoteCommandKind.Start:
                workspace.Start();
                break;
            case RemoteCommandKind.Ask:
                var isOwn = command.Files.All(path => IsReceived(workspace.Project, path));
                return CreateReply(command, isOwn && await workspace.AskAsync(command.Text, command.Files, command.Number));
            case RemoteCommandKind.BeginFile:
                return CreateReply(command, BeginFile(workspace.Project, command));
            case RemoteCommandKind.EndFile:
                var isLength = long.TryParse(command.Text, CultureInfo.InvariantCulture, out var length);
                var path = isLength && _files.TryRemove(command.Number, out var ended) ? await ended.CompleteAsync(length) : null;
                return new RemoteReply(command.Request, path is not null, default, 0, [], null, path);
            case RemoteCommandKind.DropFile:
                if (_files.TryRemove(command.Number, out var dropped))
                {
                    await dropped.DisposeAsync();
                }

                break;
            case RemoteCommandKind.GetCommands:
                return new RemoteReply(command.Request, true, default, 0, [], null, null, commands: await workspace.GetCommandsAsync());
            case RemoteCommandKind.FindFiles:
                return new RemoteReply(command.Request, true, default, 0, [], null, null, files: await workspace.FindFilesAsync(command.Text));
            case RemoteCommandKind.TakeBack:
                return CreateReply(command, await workspace.TakeBackAsync(command.Number));
            case RemoteCommandKind.Choose when command.Text.Split('\n') is [var option, var value]:
                workspace.Choose(option, value);
                break;
            case RemoteCommandKind.Resize:
                workspace.Resize(GameSize.TryParse(command.Text, out var size) ? size : default);
                break;
            case RemoteCommandKind.SendNow:
                workspace.SendNow();
                break;
            case RemoteCommandKind.Interrupt:
                workspace.Interrupt();
                break;
            case RemoteCommandKind.Run:
                workspace.Run(command.Number);
                break;
            case RemoteCommandKind.Answer when Enum.IsDefined((AgentPermissionAnswer)command.Number):
                workspace.Answer(command.Text, (AgentPermissionAnswer)command.Number);
                break;
            case RemoteCommandKind.Rename:
                workspace.Rename(command.Text);
                break;
            case RemoteCommandKind.StartNew:
                workspace.StartNew();
                break;
            case RemoteCommandKind.OpenSaved:
                workspace.OpenSaved(command.Text);
                break;
            case RemoteCommandKind.GetSaved:
                return new RemoteReply(command.Request, true, default, 0, await workspace.GetSavedAsync(), null, null);
            case RemoteCommandKind.ReadIcon:
                return new RemoteReply(command.Request, true, default, 0, [], await workspace.ReadIconAsync(), null);
            case RemoteCommandKind.Close:
                return CreateReply(command, await _workspaces.CloseAsync(workspace));
        }

        return CreateReply(command, true);
    }

    private bool BeginFile(Project project, RemoteCommand command)
    {
        if (_isOver || _files.Count >= MaxFiles || _files.ContainsKey(command.Number))
        {
            return false;
        }

        return _files.TryAdd(command.Number, new ReceivedFile(project.FilesPath, command.Text));
    }

    private static bool IsReceived(Project project, string path)
    {
        return Path.GetFullPath(path).StartsWith(Path.GetFullPath(project.FilesPath) + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path);
    }

    private static RemoteReply CreateReply(RemoteCommand command, bool isDone)
    {
        return new RemoteReply(command.Request, isDone, default, 0, [], null, null);
    }

    private void OnTabsChanged()
    {
        _areTabsNew = true;

        foreach (var (id, tab) in _tabs)
        {
            if (!_workspaces.All.Contains(tab.Workspace))
            {
                _tabs.TryRemove(id, out _);
                tab.Dispose();
            }
        }

        foreach (var workspace in _workspaces.All)
        {
            if (!_tabs.ContainsKey(workspace.Info.Id))
            {
                _tabs.TryAdd(workspace.Info.Id, new SharedTab((LocalWorkspace)workspace, _connection.TakesVideo, _changed, _frameReady));
            }
        }

        OnChanged();
    }

    private void OnChanged()
    {
        _hasNews = true;
        _signal.Writer.TryWrite(true);
    }

    private void OnFrameReady()
    {
        _signal.Writer.TryWrite(true);
    }
}
