namespace GroveGames.Canopy.Desktop.Chats;

// One line of the menu above a chat.
internal sealed class ChatMenuItem
{
    private readonly string _icon;
    private readonly string _label;
    private readonly bool _isPage;
    private readonly bool _startsGroup;
    private readonly Action _action;
    private readonly Func<bool>? _isEnabled;
    private readonly Func<string>? _details;

    // The path of a drawing of 16 by 16.
    public string Icon => _icon;
    public string Label => _label;

    // Leads to another page of the menu instead of closing it.
    public bool IsPage => _isPage;
    public bool StartsGroup => _startsGroup;
    public Action Action => _action;
    public bool IsEnabled => _isEnabled?.Invoke() ?? true;
    public string Details => _details?.Invoke() ?? string.Empty;

    public ChatMenuItem(string icon, string label, Action action, bool startsGroup = false, bool isPage = false, Func<bool>? isEnabled = null, Func<string>? details = null)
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
        _details = details;
    }
}
