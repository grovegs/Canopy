using System.Globalization;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Games;

public readonly struct GameSize : IEquatable<GameSize>
{
    private const int Min = 64;
    private const int Max = 8192;

    private readonly int _width;
    private readonly int _height;

    public int Width => _width;
    public int Height => _height;

    [JsonIgnore]
    public bool IsEmpty => _width == 0 && _height == 0;

    [JsonIgnore]
    public bool IsValid => _width is >= Min and <= Max && _height is >= Min and <= Max;

    [JsonConstructor]
    public GameSize(int width, int height)
    {
        _width = width;
        _height = height;
    }

    public static bool TryParse(ReadOnlySpan<char> text, out GameSize size)
    {
        size = default;
        text = text.Trim();
        var end = text.IndexOfAnyExceptInRange('0', '9');

        if (end <= 0)
        {
            return false;
        }

        var height = text[end..].TrimStart(" xX×*");

        if (!int.TryParse(text[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var width) || !int.TryParse(height, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        size = new GameSize(width, parsed);
        return size.IsValid;
    }

    public static bool operator ==(GameSize left, GameSize right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(GameSize left, GameSize right)
    {
        return !left.Equals(right);
    }

    public bool Equals(GameSize other)
    {
        return _width == other._width && _height == other._height;
    }

    public override bool Equals(object? obj)
    {
        return obj is GameSize other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(_width, _height);
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_width}x{_height}");
    }
}
