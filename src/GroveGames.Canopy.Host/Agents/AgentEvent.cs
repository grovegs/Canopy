namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentEvent
{
    private readonly AgentEventKind _kind;
    private readonly string _id;
    private readonly string _title;
    private readonly string _text;
    private readonly bool _isError;
    private readonly bool _canAlwaysAllow;
    private readonly bool _wasInterrupted;

    public AgentEventKind Kind => _kind;
    public string Id => _id ?? string.Empty;
    public string Title => _title ?? string.Empty;
    public string Text => _text ?? string.Empty;
    public bool IsError => _isError;
    public bool CanAlwaysAllow => _canAlwaysAllow;
    public bool WasInterrupted => _wasInterrupted;

    private AgentEvent(AgentEventKind kind, string id, string title, string text, bool isError, bool canAlwaysAllow, bool wasInterrupted = false)
    {
        _kind = kind;
        _id = id;
        _title = title;
        _text = text;
        _isError = isError;
        _canAlwaysAllow = canAlwaysAllow;
        _wasInterrupted = wasInterrupted;
    }

    public static AgentEvent SessionStarted(string id)
    {
        return new AgentEvent(AgentEventKind.SessionStarted, id, string.Empty, string.Empty, false, false);
    }

    public static AgentEvent SessionLost()
    {
        return new AgentEvent(AgentEventKind.SessionLost, string.Empty, string.Empty, string.Empty, true, false);
    }

    public static AgentEvent SessionInUse()
    {
        return new AgentEvent(AgentEventKind.SessionInUse, string.Empty, string.Empty, string.Empty, true, false);
    }

    public static AgentEvent TextReceived(string text)
    {
        return new AgentEvent(AgentEventKind.TextReceived, string.Empty, string.Empty, text, false, false);
    }

    public static AgentEvent MessageCompleted()
    {
        return new AgentEvent(AgentEventKind.MessageCompleted, string.Empty, string.Empty, string.Empty, false, false);
    }

    public static AgentEvent MessageTaken(string id)
    {
        return new AgentEvent(AgentEventKind.MessageTaken, id, string.Empty, string.Empty, false, false);
    }

    public static AgentEvent ToolStarted(string title)
    {
        return new AgentEvent(AgentEventKind.ToolStarted, string.Empty, title, string.Empty, false, false);
    }

    public static AgentEvent PermissionRequested(string id, string title, string text, bool canAlwaysAllow)
    {
        return new AgentEvent(AgentEventKind.PermissionRequested, id, title, text, false, canAlwaysAllow);
    }

    public static AgentEvent TurnCompleted(bool isError, string text)
    {
        return new AgentEvent(AgentEventKind.TurnCompleted, string.Empty, string.Empty, text, isError, false);
    }

    public static AgentEvent TurnInterrupted()
    {
        return new AgentEvent(AgentEventKind.TurnCompleted, string.Empty, string.Empty, string.Empty, false, false, true);
    }

    public static AgentEvent SignInRequired()
    {
        return new AgentEvent(AgentEventKind.SignInRequired, string.Empty, string.Empty, string.Empty, true, false);
    }

    public static AgentEvent Stopped(string text)
    {
        return new AgentEvent(AgentEventKind.Stopped, string.Empty, string.Empty, text, true, false);
    }

    public static AgentEvent SettingChanged(string optionId, string value)
    {
        return new AgentEvent(AgentEventKind.SettingChanged, optionId, string.Empty, value, false, false);
    }

    public static AgentEvent Notice(string text)
    {
        return new AgentEvent(AgentEventKind.Notice, string.Empty, string.Empty, text, false, false);
    }
}
