using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;
using SkiaSharp;

namespace GroveGames.Canopy.App.Games;

// Shows a game that comes as JPEGs or as pixels.
internal sealed class StreamGameView : Control, IGameView, IThreadPoolWorkItem
{
    private readonly IGameStream _stream;
    private readonly HashSet<ushort> _pressedKeys;
    private readonly Action _show;
    private byte[] _frame;
    private WriteableBitmap? _shown;
    private WriteableBitmap? _next;
    private int _isDecoding;
    private long _shownFrames;

    public bool IsRunning => _stream.IsRunning;
    public long ShownFrames => _shownFrames;

    public event Action? RunningChanged;

    public StreamGameView(IGameStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        _stream = stream;
        _pressedKeys = [];
        _show = Show;
        _frame = [];
        ClipToBounds = true;
        Focusable = true;
        stream.RunningChanged += () => Dispatcher.UIThread.Post(() => RunningChanged?.Invoke());
        stream.FrameReady += Decode;
    }

    public void SetPaused(bool isPaused)
    {
        _stream.SetPaused(isPaused);
    }

    public override void Render(DrawingContext context)
    {
        // Without a fill the control takes no pointer input.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        if (_shown is { } shown)
        {
            // While the window changes its size, frames of the old one still arrive.
            context.DrawImage(shown, GamePicture.Fit(Bounds.Size, shown.PixelSize.Width, shown.PixelSize.Height));
        }
    }

    // Off the UI thread, because a large frame takes several milliseconds.
    void IThreadPoolWorkItem.Execute()
    {
        if (_stream.TryTakeFrame(ref _frame, out var length) && Read(length))
        {
            Dispatcher.UIThread.Post(_show, DispatcherPriority.Render);
            return;
        }

        FinishDecoding();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _stream.SetView((int)finalSize.Width, (int)finalSize.Height, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        return finalSize;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        SendPointer(GamePointerPhase.Pressed, e, e.GetCurrentPoint(this).Properties.PointerUpdateKind.GetMouseButton());
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        SendPointer(GamePointerPhase.Moved, e, MouseButton.Left);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        SendPointer(GamePointerPhase.Released, e, e.InitialPressMouseButton);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _stream.SendScroll(e.Delta.X, e.Delta.Y);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var usage = KeyUsage.Get(e.PhysicalKey);

        // Cmd belongs to the app and the system, not to the game.
        if (!IsRunning || usage == 0 || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            return;
        }

        e.Handled = true;

        if (_pressedKeys.Add(usage))
        {
            _stream.SendKey(usage, e.KeySymbol ?? string.Empty, true);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        var usage = KeyUsage.Get(e.PhysicalKey);

        if (_pressedKeys.Remove(usage))
        {
            _stream.SendKey(usage, e.KeySymbol ?? string.Empty, false);
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _pressedKeys.Clear();
        _stream.ResetInput();
    }

    private void SendPointer(GamePointerPhase phase, PointerEventArgs e, MouseButton button)
    {
        if (!IsRunning || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        // Another device may have given the game a size that does not fit here.
        var picture = _shown is { } shown ? GamePicture.Fit(Bounds.Size, shown.PixelSize.Width, shown.PixelSize.Height) : new Rect(Bounds.Size);
        var point = e.GetPosition(this);
        var gameButton = button switch
        {
            MouseButton.Right => GamePointerButton.Right,
            MouseButton.Middle => GamePointerButton.Middle,
            _ => GamePointerButton.Left,
        };
        _stream.SendPointer(phase, gameButton, (point.X - picture.X) / picture.Width, (point.Y - picture.Y) / picture.Height);
    }

    // Frames that come while one is being decoded or shown wait in the stream, where only the newest stays.
    private void Decode()
    {
        if (Interlocked.Exchange(ref _isDecoding, 1) == 0)
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }
    }

    private void FinishDecoding()
    {
        Volatile.Write(ref _isDecoding, 0);

        if (_stream.HasFrame)
        {
            Decode();
        }
    }

    private unsafe bool Read(int length)
    {
        if (RawPicture.TryRead(_frame.AsSpan(0, length), out var width, out var height))
        {
            Copy(_frame.AsSpan(RawPicture.HeaderSize, length - RawPicture.HeaderSize), new PixelSize(width, height));
            return true;
        }

        fixed (byte* pointer = _frame)
        {
            using var data = SKData.Create((nint)pointer, length);
            using var codec = SKCodec.Create(data);

            if (codec is null)
            {
                return false;
            }

            var size = new PixelSize(codec.Info.Width, codec.Info.Height);
            using var target = Lock(size);
            var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            return codec.GetPixels(info, target.Address, target.RowBytes, SKCodecOptions.Default) == SKCodecResult.Success;
        }
    }

    private unsafe void Copy(ReadOnlySpan<byte> pixels, PixelSize size)
    {
        using var target = Lock(size);
        var row = size.Width * RawPicture.PixelSize;

        for (var y = 0; y < size.Height; y++)
        {
            pixels.Slice(y * row, row).CopyTo(new Span<byte>((byte*)target.Address + y * target.RowBytes, row));
        }
    }

    private ILockedFramebuffer Lock(PixelSize size)
    {
        if (_next?.PixelSize != size)
        {
            _next?.Dispose();
            _next = new WriteableBitmap(size, new Vector(96, 96), PixelFormats.Bgra8888, AlphaFormat.Opaque);
        }

        return _next.Lock();
    }

    private void Show()
    {
        (_shown, _next) = (_next, _shown);
        _shownFrames++;
        InvalidateVisual();
        FinishDecoding();
    }
}
