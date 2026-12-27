using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

// The answers one request takes. An agent names them as it likes, but says what kind each of them is.
internal readonly struct AcpPermission
{
    private readonly string? _allowOnce;
    private readonly string? _allowAlways;
    private readonly string? _reject;

    public bool CanAlwaysAllow => _allowAlways is not null;

    private AcpPermission(string? allowOnce, string? allowAlways, string? reject)
    {
        _allowOnce = allowOnce;
        _allowAlways = allowAlways;
        _reject = reject;
    }

    public static AcpPermission Read(JsonElement parameters)
    {
        string? allowOnce = null;
        string? allowAlways = null;
        string? reject = null;

        foreach (var option in AgentJson.GetItems(parameters, "options"u8))
        {
            var id = AgentJson.GetString(option, "optionId"u8);

            switch (AgentJson.GetString(option, "kind"u8))
            {
                case "allow_once":
                    allowOnce ??= id;
                    break;
                case "allow_always":
                    allowAlways ??= id;
                    break;
                case "reject_once":
                    reject = id;
                    break;
                case "reject_always":
                    reject ??= id;
                    break;
            }
        }

        return new AcpPermission(allowOnce, allowAlways, reject);
    }

    // Never answers with more than the user allowed. Null cancels the request.
    public string? Choose(AgentPermissionAnswer answer)
    {
        return answer switch
        {
            AgentPermissionAnswer.Allow => _allowOnce,
            AgentPermissionAnswer.AlwaysAllow => _allowAlways ?? _allowOnce,
            _ => _reject,
        };
    }
}
