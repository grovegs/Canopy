using System.Globalization;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;
using SkiaSharp;

namespace GroveGames.Canopy.App.Examples;

internal sealed class ExampleGame : IGameStream, IDisposable
{
    private const int Width = 360;
    private const int DefaultHeight = 640;
    private const int MinHeight = 200;
    private const int MaxHeight = 780;
    private const int FewLeaves = 7;
    private const int ManyLeaves = 14;
    private const float LeafSize = 18;
    private const float CatchDistance = 40;
    private const float RingTime = 0.35f;
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(16);

    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock;
    private readonly ITimer _timer;
    private readonly Random _random;
    private readonly ExampleLeaf[] _leaves;
    private readonly SKPath _leaf;
    private readonly SKPaint _paint;
    private readonly SKFont _font;
    private byte[] _frame;
    private SKSurface _surface;
    private int _height;
    private int _count;
    private int _score;
    private SKTextBlob? _scoreText;
    private float _scoreWidth;
    private float _speed;
    private SKColor _color;
    private SKPoint _ring;
    private float _ringLeft;
    private long _drawnAt;
    private bool _hasFrame;
    private bool _disposed;

    public bool IsRunning => true;
    public bool HasFrame => _hasFrame;
    public int Score => _score;
    public int Count => _count;
    public float Speed => _speed;
    public bool IsGolden => _color == SKColors.Gold;

    public event Action? RunningChanged
    {
        add { }
        remove { }
    }

    public event Action? FrameReady;

    public ExampleGame(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _lock = new Lock();
        _random = new Random();
        _leaves = new ExampleLeaf[ManyLeaves];
        _leaf = SKPath.ParseSvgPathData("M0,-18 C16,-10 16,8 0,18 C-16,8 -16,-10 0,-18 Z");
        _paint = new SKPaint { IsAntialias = true };
        _font = new SKFont(SKTypeface.Default, 40);
        _count = FewLeaves;
        _speed = 1;
        _color = new SKColor(0xFF6CC24A);
        _height = DefaultHeight;
        (_frame, _surface) = CreateSurface(DefaultHeight);
        ShowScore(0);

        for (var i = 0; i < _leaves.Length; i++)
        {
            _leaves[i] = CreateLeaf(_random.NextSingle() * _height);
        }

        _timer = timeProvider.CreateTimer(static state => ((ExampleGame)state!).Tick(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Apply(ExampleChange change)
    {
        lock (_lock)
        {
            switch (change)
            {
                case ExampleChange.Faster:
                    _speed = Math.Min(_speed * 1.6f, 5);
                    break;
                case ExampleChange.Slower:
                    _speed = Math.Max(_speed / 1.6f, 0.4f);
                    break;
                case ExampleChange.More:
                    _count = ManyLeaves;
                    break;
                case ExampleChange.Golden:
                    _color = SKColors.Gold;
                    break;
            }
        }
    }

    public void Resize(GameSize size)
    {
        lock (_lock)
        {
            _height = size.IsEmpty ? DefaultHeight : Math.Clamp((int)((long)Width * size.Height / size.Width), MinHeight, MaxHeight);
            _surface.Dispose();
            (_frame, _surface) = CreateSurface(_height);
            _hasFrame = false;
        }
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        lock (_lock)
        {
            length = _hasFrame ? _frame.Length : 0;

            if (length == 0)
            {
                return false;
            }

            if (buffer.Length < length)
            {
                buffer = new byte[length];
            }

            _frame.CopyTo(buffer, 0);
            _hasFrame = false;
            return true;
        }
    }

    public void SetView(int width, int height, double scale)
    {
    }

    public void SetPaused(bool isPaused)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _drawnAt = _timeProvider.GetTimestamp();
            _timer.Change(isPaused ? Timeout.InfiniteTimeSpan : TimeSpan.Zero, isPaused ? Timeout.InfiniteTimeSpan : s_interval);
        }
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        if (phase != GamePointerPhase.Pressed)
        {
            return;
        }

        lock (_lock)
        {
            var point = new SKPoint((float)x * Width, (float)y * _height);

            for (var i = 0; i < _count; i++)
            {
                if (SKPoint.Distance(_leaves[i].Position, point) > CatchDistance)
                {
                    continue;
                }

                ShowScore(_score + 1);
                _ring = _leaves[i].Position;
                _ringLeft = RingTime;
                _leaves[i] = CreateLeaf(-LeafSize);
                return;
            }
        }
    }

    public void SendScroll(double x, double y)
    {
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
    }

    public void ResetInput()
    {
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _hasFrame = false;
            _timer.Dispose();
            _surface.Dispose();
            _leaf.Dispose();
            _scoreText?.Dispose();
            _paint.Dispose();
            _font.Dispose();
        }
    }

    internal void Tick()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            var now = _timeProvider.GetTimestamp();
            var seconds = Math.Min((float)_timeProvider.GetElapsedTime(_drawnAt, now).TotalSeconds, 0.1f);
            _drawnAt = now;
            Move(seconds);
            Draw();
            _hasFrame = true;
        }

        FrameReady?.Invoke();
    }

    private static (byte[] Frame, SKSurface Surface) CreateSurface(int height)
    {
        var frame = GC.AllocateArray<byte>(RawPicture.GetLength(Width, height), pinned: true);
        RawPicture.WriteHeader(frame, Width, height);
        var pixels = Marshal.UnsafeAddrOfPinnedArrayElement(frame, RawPicture.HeaderSize);
        return (frame, SKSurface.Create(new SKImageInfo(Width, height, SKColorType.Bgra8888, SKAlphaType.Opaque), pixels, Width * RawPicture.PixelSize));
    }

    private ExampleLeaf CreateLeaf(float y)
    {
        return new ExampleLeaf(new SKPoint(LeafSize * 2 + _random.NextSingle() * (Width - LeafSize * 4), y), 70 + _random.NextSingle() * 70, _random.NextSingle() * MathF.Tau);
    }

    private void ShowScore(int score)
    {
        var text = score.ToString(CultureInfo.InvariantCulture);
        _score = score;
        _scoreText?.Dispose();
        _scoreText = SKTextBlob.Create(text, _font);
        _scoreWidth = _font.MeasureText(text);
    }

    private void Move(float seconds)
    {
        _ringLeft = Math.Max(0, _ringLeft - seconds);

        for (var i = 0; i < _count; i++)
        {
            _leaves[i] = _leaves[i].Position.Y > _height + LeafSize ? CreateLeaf(-LeafSize) : _leaves[i].Move(seconds, _speed);
        }
    }

    private void Draw()
    {
        var canvas = _surface.Canvas;
        canvas.Clear(new SKColor(0xFF10323F));
        _paint.Style = SKPaintStyle.Fill;
        _paint.Color = new SKColor(0xFF16434F);
        canvas.DrawCircle(Width * 0.2f, _height, Width * 0.45f, _paint);
        canvas.DrawCircle(Width * 0.85f, _height, Width * 0.35f, _paint);
        _paint.Color = _color;

        for (var i = 0; i < _count; i++)
        {
            canvas.Save();
            canvas.Translate(_leaves[i].Position);
            canvas.RotateRadians(_leaves[i].Angle);
            canvas.DrawPath(_leaf, _paint);
            canvas.Restore();
        }

        _paint.Color = SKColors.White;
        canvas.DrawText(_scoreText, (Width - _scoreWidth) / 2, 64, _paint);

        if (_ringLeft > 0)
        {
            _paint.Style = SKPaintStyle.Stroke;
            _paint.StrokeWidth = 3;
            _paint.Color = SKColors.White.WithAlpha((byte)(255 * _ringLeft / RingTime));
            canvas.DrawCircle(_ring, LeafSize + 40 * (1 - _ringLeft / RingTime), _paint);
        }

        canvas.Flush();
    }
}
