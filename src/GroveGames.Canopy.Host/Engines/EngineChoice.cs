namespace GroveGames.Canopy.Host.Engines;

public readonly struct EngineChoice
{
    private readonly EngineChoiceKind _kind;
    private readonly string _label;
    private readonly string _value;

    public EngineChoiceKind Kind => _kind;
    public string Label => _label ?? string.Empty;
    public string Value => _value ?? string.Empty;

    public EngineChoice(EngineChoiceKind kind, string label, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(value);

        _kind = kind;
        _label = label;
        _value = value;
    }
}
