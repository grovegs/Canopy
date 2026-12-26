namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentSignInMethod
{
    private readonly string _id;
    private readonly string _label;

    public string Id => _id;
    public string Label => _label;

    public AgentSignInMethod(string id, string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(label);

        _id = id;
        _label = label;
    }
}
