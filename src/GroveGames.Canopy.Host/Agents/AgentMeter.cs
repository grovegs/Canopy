using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentMeter : IEquatable<AgentMeter>
{
    private const double Full = 100;

    private readonly string _name;
    private readonly string _scope;
    private readonly double _used;
    private readonly DateTimeOffset? _resetsAt;

    public string Name => _name ?? string.Empty;
    public string Scope => _scope ?? string.Empty;
    public double Used => _used;
    public DateTimeOffset? ResetsAt => _resetsAt;

    [JsonConstructor]
    public AgentMeter(string name, string scope, double used, DateTimeOffset? resetsAt)
    {
        _name = name;
        _scope = scope;
        _used = double.IsFinite(used) ? Math.Clamp(used, 0, Full) : 0;
        _resetsAt = resetsAt;
    }

    public static bool operator ==(AgentMeter left, AgentMeter right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(AgentMeter left, AgentMeter right)
    {
        return !left.Equals(right);
    }

    public int GetLeft(DateTimeOffset now)
    {
        return HasReset(now) ? (int)Full : (int)Math.Round(Full - _used);
    }

    public bool HasReset(DateTimeOffset now)
    {
        return _resetsAt <= now;
    }

    public bool Equals(AgentMeter other)
    {
        return Name == other.Name && Scope == other.Scope && _used == other._used && _resetsAt == other._resetsAt;
    }

    public override bool Equals(object? obj)
    {
        return obj is AgentMeter other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Name, Scope, _used, _resetsAt);
    }
}
