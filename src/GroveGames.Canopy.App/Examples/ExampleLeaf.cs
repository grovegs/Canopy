using SkiaSharp;

namespace GroveGames.Canopy.App.Examples;

internal readonly struct ExampleLeaf
{
    private const float Sway = 24;

    private readonly SKPoint _position;
    private readonly float _speed;
    private readonly float _phase;

    public SKPoint Position => _position;
    public float Angle => MathF.Sin(_phase) * 0.8f;

    public ExampleLeaf(SKPoint position, float speed, float phase)
    {
        _position = position;
        _speed = speed;
        _phase = phase;
    }

    public ExampleLeaf Move(float seconds, float factor)
    {
        var phase = _phase + seconds * 2;
        var x = _position.X + MathF.Cos(phase) * Sway * seconds;
        return new ExampleLeaf(new SKPoint(x, _position.Y + _speed * factor * seconds), _speed, phase % MathF.Tau);
    }
}
