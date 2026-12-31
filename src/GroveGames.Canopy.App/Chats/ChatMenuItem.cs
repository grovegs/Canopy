namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatMenuItem
{
    private readonly string _icon;
    private readonly string _label;
    private readonly bool _isPage;
    private readonly bool _startsGroup;
    private readonly Action _action;
    private readonly Func<bool>? _isEnabled;

    public string Icon => _icon;
    public string Label => _label;

    public bool IsPage => _isPage;
    public bool StartsGroup => _startsGroup;
    public Action Action => _action;
    public bool IsEnabled => _isEnabled?.Invoke() ?? true;

    public ChatMenuItem(string icon, string label, Action action, bool startsGroup = false, bool isPage = false, Func<bool>? isEnabled = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(action);

        _icon = icon;
        _label = label;
        _action = action;
        _startsGroup = startsGroup;
        _isPage = isPage;
        _isEnabled = isEnabled;
    }
}
