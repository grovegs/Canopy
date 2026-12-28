using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Games;

// The game of a link for devices that cannot reach the GPU texture. Does only the work that somebody who watches needs.
[SupportedOSPlatform("macos")]
internal sealed class LinkGameStream : IPictureStream, IDisposable, IThreadPoolWorkItem
{
    private const int NoSlot = -1;

    private readonly GameLink _link;
    private readonly FrameBuffer _frames;
    private readonly Lock _surfacesLock;
    private GameSurfaces? _surfaces;
    private MacFrameEncoder? _encoder;
    private ApplePictureConverter? _converter;
    private volatile bool _isRunning;
    private volatile bool _isPaused;
    private volatile bool _wantsJpegs;
    private volatile bool _wantsPictures;
    private int _slot;
    private int _isEncoding;

    public bool IsRunning => _isRunning;
    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;
    public event Action<nint>? PictureReady;

    // In pixels. Comes from any thread.
    public event Action<GameSize>? ViewChanged;

    public LinkGameStream(GameLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        _link = link;
        _frames = new FrameBuffer();
        _surfacesLock = new Lock();
        _slot = NoSlot;
        _isPaused = true;
        _wantsJpegs = true;
        link.SurfacesReceived += OnSurfacesReceived;
        link.FrameReady += OnFrameReady;
        link.Disconnected += OnDisconnected;
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    // The game cannot change its own size. The engine can.
    public void SetView(int width, int height, double scale)
    {
        ViewChanged?.Invoke(new GameSize((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
    }

    public void SetPaused(bool isPaused)
    {
        if (_isPaused == isPaused)
        {
            return;
        }

        _isPaused = isPaused;
        _link.SetWatched(!isPaused);
    }

    public void SetWanted(bool jpegs, bool pictures)
    {
        _wantsJpegs = jpegs;
        _wantsPictures = pictures;
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        _link.SendPointer(phase, button, x, y);
    }

    public void SendScroll(double x, double y)
    {
        _link.SendScroll(x, y);
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        _link.SendKey(usage, isPressed);
    }

    public void ResetInput()
    {
        _link.ResetInput();
    }

    // Comes after the link is disposed, which sends no more events.
    public void Dispose()
    {
        ReplaceSurfaces(null);
    }

    // Off the link's thread, which has the window waiting for the same frame.
    void IThreadPoolWorkItem.Execute()
    {
        var slot = Interlocked.Exchange(ref _slot, NoSlot);

        if (slot != NoSlot)
        {
            var picture = Convert(slot);
            _link.Release(slot);

            if (picture != 0)
            {
                Share(picture);
                AppleMedia.CFRelease(picture);
            }
        }

        Volatile.Write(ref _isEncoding, 0);

        if (Volatile.Read(ref _slot) != NoSlot)
        {
            Encode();
        }
    }

    private void Encode()
    {
        if (Interlocked.Exchange(ref _isEncoding, 1) == 0)
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }
    }

    // Both kinds come from the same picture. A JPEG straight from the texture would have the colors of television, which nobody expects in one.
    private void Share(nint picture)
    {
        if (_wantsPictures)
        {
            PictureReady?.Invoke(picture);
        }

        if (_wantsJpegs && TryEncode(picture))
        {
            FrameReady?.Invoke();
        }
    }

    private nint Convert(int slot)
    {
        lock (_surfacesLock)
        {
            if (_surfaces is not { } surfaces || slot >= surfaces.Handles.Length)
            {
                return 0;
            }

            _converter ??= new ApplePictureConverter(surfaces.Width, surfaces.Height);
            return _converter.Convert(surfaces.Handles[slot]);
        }
    }

    private bool TryEncode(nint picture)
    {
        lock (_surfacesLock)
        {
            // The game can have ended in the meantime.
            if (_surfaces is not { } surfaces)
            {
                return false;
            }

            _encoder ??= new MacFrameEncoder(surfaces.Width & ~1, surfaces.Height & ~1);

            if (!_encoder.TryEncode(picture, out var frame))
            {
                return false;
            }

            _frames.Write(frame);
            return true;
        }
    }

    private void ReplaceSurfaces(GameSurfaces? surfaces)
    {
        Interlocked.Exchange(ref _slot, NoSlot);

        lock (_surfacesLock)
        {
            if (_surfaces is { } old)
            {
                _link.ReleaseSurfaces(old);
            }

            _encoder?.Dispose();
            _encoder = null;
            _converter?.Dispose();
            _converter = null;
            _surfaces = surfaces;
            _frames.Clear();
        }

        _isRunning = surfaces is not null;
        RunningChanged?.Invoke();
    }

    private void OnSurfacesReceived(GameSurfaces surfaces)
    {
        _link.RetainSurfaces(surfaces);
        ReplaceSurfaces(surfaces);
    }

    private void OnDisconnected()
    {
        ReplaceSurfaces(null);
    }

    private void OnFrameReady(int slot)
    {
        if (_isPaused)
        {
            return;
        }

        _link.Retain(slot);
        var stale = Interlocked.Exchange(ref _slot, slot);

        if (stale != NoSlot)
        {
            _link.Release(stale);
        }

        Encode();
    }
}
