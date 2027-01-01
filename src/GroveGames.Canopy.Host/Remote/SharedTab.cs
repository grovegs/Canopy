using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class SharedTab : IDisposable
{
    private readonly LocalWorkspace _workspace;
    private readonly GameViewer? _game;
    private readonly bool _takesVideo;
    private readonly Action _changed;
    private readonly Action _frameReady;
    private readonly Lock _videoLock;
    private volatile VideoSender? _video;
    private volatile bool _isStateNew;
    private int _firstNew;
    private int _sentMessages;
    private int _sentLength;
    private byte[] _picture;
    private bool _disposed;

    public LocalWorkspace Workspace => _workspace;
    public GameViewer? Game => _game;

    public SharedTab(LocalWorkspace workspace, bool takesVideo, Action changed, Action frameReady)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(frameReady);

        _workspace = workspace;
        _takesVideo = takesVideo;
        _changed = changed;
        _frameReady = frameReady;
        _videoLock = new Lock();
        _isStateNew = true;
        _picture = [];
        workspace.StateChanged += OnStateChanged;
        workspace.MessagesChanged += OnMessagesChanged;
        _game = workspace.OpenGame();

        if (_game is not null)
        {
            StartVideo();
            _game.FrameReady += frameReady;
        }
    }

    public void Collect(List<byte[]> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var id = _workspace.Info.Id;

        if (_isStateNew)
        {
            _isStateNew = false;
            messages.Add(RemoteMessage.Create(RemoteMessageKind.State, new RemoteState(id, GetState()), RemoteJsonContext.Default.RemoteState));
        }

        var all = _workspace.Messages;

        if (_firstNew > all.Count || (_firstNew == all.Count && _sentMessages == all.Count))
        {
            return;
        }

        var known = _firstNew == _sentMessages - 1 && _firstNew < all.Count && all[_firstNew].Text.Length >= _sentLength ? _sentLength : 0;
        var changed = new ChatMessage[all.Count - _firstNew];

        for (var i = 0; i < changed.Length; i++)
        {
            var message = all[_firstNew + i];
            changed[i] = i == 0 && known > 0 ? new ChatMessage(message.Kind, message.Text[known..]) : message;
        }

        messages.Add(RemoteMessage.Create(RemoteMessageKind.Chat, new RemoteChat(id, _firstNew, known, [.. changed]), RemoteJsonContext.Default.RemoteChat));
        _sentMessages = all.Count;
        _sentLength = all.Count > 0 ? all[^1].Text.Length : 0;
        _firstNew = all.Count;
    }

    public bool TryTakeVideo(ref byte[] buffer, out int length)
    {
        length = 0;

        if (_game is null || (_video ?? StartVideo()) is not { } video)
        {
            return false;
        }

        if (video.TryTake(ref buffer, out length))
        {
            video.OnSent();
            return true;
        }

        if (!video.CanSubmit)
        {
            return false;
        }

        if (_game.TryTakePicture(out var picture))
        {
            video.TrySubmit(picture);
            AppleMedia.CFRelease(picture);
        }
        else if (_game.TryTakeFrame(ref _picture, out var size))
        {
            video.TrySubmit(_picture.AsSpan(0, size));
        }

        return false;
    }

    public void RestartVideo()
    {
        _video?.Restart();
    }

    public void OnFrameReceived()
    {
        _video?.OnReceived();
        _frameReady();
    }

    public void Dispose()
    {
        _workspace.StateChanged -= OnStateChanged;
        _workspace.MessagesChanged -= OnMessagesChanged;

        if (_game is not null)
        {
            _game.FrameReady -= _frameReady;
            _game.Dispose();
        }

        lock (_videoLock)
        {
            _disposed = true;
            _video?.Dispose();
        }
    }

    private VideoSender? StartVideo()
    {
        if (!_takesVideo || !VideoCodec.CanEncode)
        {
            return null;
        }

        lock (_videoLock)
        {
            if (_video is null && !_disposed)
            {
                _video = new VideoSender(TimeProvider.System, _frameReady);
                OnStateChanged();
            }

            return _video;
        }
    }

    private WorkspaceState GetState()
    {
        var state = _workspace.State;

        if (_video is not null || state.IsAsking || !state.IsGameRunning)
        {
            return state;
        }

        return state.HideGame(_takesVideo
            ? new WorkspaceNotice("The other computer cannot send the game yet. It is still downloading its video codec, or “Games on other devices” is off in its Settings.", string.Empty, [])
            : new WorkspaceNotice("This device cannot show the game. Update Canopy on it. On Windows and Linux, “Games on other devices” also has to be on in Settings.", string.Empty, []));
    }

    private void OnStateChanged()
    {
        _isStateNew = true;
        _changed();
    }

    private void OnMessagesChanged(int first)
    {
        _firstNew = Math.Min(_firstNew, first);

        if (first == 0)
        {
            _sentMessages = Math.Max(_sentMessages, 1);
            _sentLength = int.MaxValue;
        }

        _changed();
    }
}
