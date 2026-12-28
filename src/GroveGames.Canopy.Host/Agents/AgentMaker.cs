namespace GroveGames.Canopy.Host.Agents;

public static class AgentMaker
{
    public static string? Find(string agentName)
    {
        ArgumentNullException.ThrowIfNull(agentName);

        return agentName switch
        {
            "Claude" => "Anthropic",
            "Codex" => "OpenAI",
            "Antigravity" => "Google",
            "Grok" => "xAI",
            _ => null,
        };
    }
}
