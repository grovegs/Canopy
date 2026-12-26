using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace GameViewSpike;

/// <summary>Shows the game's shared surfaces through the compositor and sends pointer input back.</summary>
internal sealed class GameView : Control
{
    private readonly GameLink _link;
    private readonly nint _acquired = Mac.CreateSharedEvent();
    private readonly nint _released = Mac.CreateSharedEvent();
    private readonly Lock _lock = new();
    private ICompositionGpuInterop? _interop;
    private CompositionDrawingSurface? _surface;
    private CompositionSurfaceVisual? _visual;
    private ICompositionImportedGpuSemaphore? _wait, _signal;
    private ICompositionImportedGpuImage[] _images = [];
    private nint[] _handles = [];
    private PixelSize _size;
    private Rect _target;
    private (int Slot, ulong Number)? _pending;
    private (int Width, int Height, nint[] Handles)? _announced;
    private ulong _signalValue;

    public GameView(GameLink link)
    {
        _link = link;
        ClipToBounds = true;
        link.SurfacesChanged += (width, height, handles) =>
        {
            _announced = (width, height, handles);
            Dispatcher.UIThread.Post(Import);
        };
        link.FrameReady += OnFrameReady;
    }

    public string Info { get; private set; } = "Waiting for Unity…";

    public PixelSize SurfaceSize => _size;

    /// <summary>Where the picture sits inside this control (letterboxed).</summary>
    public Rect PictureBounds => _target;

    /// <summary>Raised on the link thread with the surface, before the frame is shown.</summary>
    public event Action<nint, long>? FrameReceived;

    /// <summary>Raised on the UI thread once the compositor has taken the frame.</summary>
    public event Action<ulong, long>? FrameShown;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size)); // also makes the area hit-testable
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var compositor = ElementComposition.GetElementVisual(this)!.Compositor;
        _interop = await compositor.TryGetCompositionGpuInterop();
        if (_interop is null || !_interop.SupportedImageHandleTypes.Contains(KnownPlatformGraphicsExternalImageHandleTypes.IOSurfaceRef))
        {
            Info = "This renderer cannot import IOSurface";
            return;
        }

        _wait = _interop.ImportSemaphore(new PlatformHandle(_acquired, KnownPlatformGraphicsExternalSemaphoreHandleTypes.MetalSharedEvent));
        _signal = _interop.ImportSemaphore(new PlatformHandle(_released, KnownPlatformGraphicsExternalSemaphoreHandleTypes.MetalSharedEvent));
        _surface = compositor.CreateDrawingSurface();
        _visual = compositor.CreateSurfaceVisual();
        _visual.Surface = _surface;
        ElementComposition.SetElementChildVisual(this, _visual);
        Import();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize);
        return finalSize;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) => SendPointer(1, e);

    protected override void OnPointerMoved(PointerEventArgs e) => SendPointer(0, e);

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => SendPointer(2, e);

    private void SendPointer(uint phase, PointerEventArgs e)
    {
        if (_target.Width <= 0)
        {
            return;
        }

        var point = e.GetPosition(this);
        _link.SendPointer(phase, (point.X - _target.X) / _target.Width, (point.Y - _target.Y) / _target.Height);
    }

    private void Place(Size bounds)
    {
        if (_visual is null || _size.Width == 0)
        {
            return;
        }

        var scale = Math.Min(bounds.Width / _size.Width, bounds.Height / _size.Height);
        var size = new Size(_size.Width * scale, _size.Height * scale);
        _target = new Rect(new Point((bounds.Width - size.Width) / 2, (bounds.Height - size.Height) / 2), size);
        _visual.Size = new Vector(size.Width, size.Height);
        _visual.Offset = new Vector3D(_target.X, _target.Y, 0);
    }

    private void Import()
    {
        if (_interop is null || _announced is not { } a)
        {
            return;
        }

        var handles = a.Handles;
        _images = Array.ConvertAll(handles, handle => _interop.ImportImage(
            new PlatformHandle(handle, KnownPlatformGraphicsExternalImageHandleTypes.IOSurfaceRef),
            new PlatformGraphicsExternalImageProperties
            {
                Width = a.Width,
                Height = a.Height,
                Format = PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm,
                TopLeftOrigin = true,
            }));
        lock (_lock)
        {
            _handles = handles;
        }

        _size = new PixelSize(a.Width, a.Height);
        Info = $"{a.Width}×{a.Height} IOSurface";
        Place(Bounds.Size);
    }

    private void OnFrameReady(int slot, ulong number)
    {
        var received = Stopwatch.GetTimestamp();
        nint handle;
        lock (_lock)
        {
            handle = slot < _handles.Length ? _handles[slot] : 0;
        }

        if (handle == 0)
        {
            _link.Release(slot);
            return;
        }

        FrameReceived?.Invoke(handle, received);

        // Only the newest frame matters: hand back one the UI thread has not picked up yet.
        (int Slot, ulong Number)? stale;
        lock (_lock)
        {
            stale = _pending;
            _pending = (slot, number);
        }

        if (stale is { } old)
        {
            _link.Release(old.Slot);
            return;
        }

        Dispatcher.UIThread.Post(Show, DispatcherPriority.Render);
    }

    private async void Show()
    {
        (int Slot, ulong Number) frame;
        lock (_lock)
        {
            frame = _pending!.Value;
            _pending = null;
        }

        // Unity reports a frame only after the GPU finished it, so the acquire event (value 0) is already met.
        var value = ++_signalValue;
        await _surface!.UpdateWithTimelineSemaphoresAsync(_images[frame.Slot], _wait!, 0, _signal!, value);
        FrameShown?.Invoke(frame.Number, Stopwatch.GetTimestamp());
        while (Mac.SignaledValue(_released) < value)
        {
            await Task.Delay(1);
        }

        _link.Release(frame.Slot);
    }
}
