using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

// What one device already knows about a tab, and what it still has to hear.
internal sealed class SharedTab : IDisposable
{
    private const int MaxFramesOnTheWay = 3;

    private readonly LocalWorkspace _workspace;
    private readonly GameViewer? _game;
    private readonly VideoSender? _video;
    private readonly Action _changed;
    private readonly Action _frameReady;
    private bool _isStateNew;
    private int _firstNew;
    private int _sentMessages;
    private int _sentLength;
    private int _framesOnTheWay;
    private byte[] _jpeg;

    public LocalWorkspace Workspace => _workspace;
    public GameViewer? Game => _game;

    // The changed action comes from the UI thread, the other one from any.
    public SharedTab(LocalWorkspace workspace, VideoSender? video, Action changed, Action frameReady)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(frameReady);

        _workspace = workspace;
        _video = video;
        _changed = changed;
        _frameReady = frameReady;
        _isStateNew = true;
        _jpeg = [];
        workspace.StateChanged += OnStateChanged;
        workspace.MessagesChanged += OnMessagesChanged;
        _game = workspace.OpenGame(video is not null);

        if (_game is not null)
        {
            _game.FrameReady += frameReady;
        }
    }

    // However much changed since the last time, it becomes at most two messages.
    public void Collect(List<byte[]> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        var id = _workspace.Info.Id;

        if (_isStateNew)
        {
            _isStateNew = false;
            messages.Add(RemoteMessage.Create(RemoteMessageKind.State, new RemoteState(id, _workspace.State), RemoteJsonContext.Default.RemoteState));
        }

        var all = _workspace.Messages;

        if (_firstNew > all.Count || (_firstNew == all.Count && _sentMessages == all.Count))
        {
            return;
        }

        // Only the last message grows. Any other change means a different conversation.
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

    // A slow device gets fewer frames instead of old ones. Call it until it returns false.
    public bool TryTakeFrame(ref byte[] buffer, out RemoteMessageKind kind, out int length)
    {
        kind = RemoteMessageKind.Frame;
        length = 0;

        if (_game is null)
        {
            return false;
        }

        if (_video is not null)
        {
            return TryTakeVideo(_game, _video, ref buffer, out kind, out length);
        }

        if (Volatile.Read(ref _framesOnTheWay) >= MaxFramesOnTheWay || !_game.TryTakeFrame(ref buffer, out length))
        {
            return false;
        }

        Interlocked.Increment(ref _framesOnTheWay);
        return true;
    }

    public void RestartVideo()
    {
        _video?.Restart();
    }

    public void OnFrameReceived()
    {
        _video?.OnReceived();

        if (Interlocked.Decrement(ref _framesOnTheWay) < 0)
        {
            Interlocked.Increment(ref _framesOnTheWay);
        }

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

        _video?.Dispose();
    }

    private bool TryTakeVideo(GameViewer game, VideoSender video, ref byte[] buffer, out RemoteMessageKind kind, out int length)
    {
        kind = RemoteMessageKind.Video;

        if (video.TryTake(ref buffer, out length))
        {
            video.OnSent();
            return true;
        }

        if (!video.CanSubmit)
        {
            return false;
        }

        if (game.TryTakePicture(out var picture))
        {
            video.TrySubmit(picture);
            AppleMedia.CFRelease(picture);
            return false;
        }

        if (!game.TryTakeFrame(ref _jpeg, out var size) || video.TrySubmit(_jpeg.AsSpan(0, size)))
        {
            return false;
        }

        // What cannot be encoded still arrives, only larger.
        kind = RemoteMessageKind.Frame;
        (_jpeg, buffer) = (buffer, _jpeg);
        length = size;
        video.OnSent();
        return true;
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
