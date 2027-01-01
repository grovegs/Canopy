namespace GroveGames.Canopy.Host.Engines;

public readonly struct EngineCommand
{
    private readonly string _name;
    private readonly string _description;

    public string Name => _name ?? string.Empty;
    public string Description => _description ?? string.Empty;

    public EngineCommand(string name, string description)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(description);

        _name = name;
        _description = description;
    }
}
