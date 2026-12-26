namespace GroveGames.Canopy.Desktop.Chats;

internal readonly struct Suggestion
{
    private readonly string _text;
    private readonly string _label;
    private readonly string _details;

    // What goes into the message.
    public string Text => _text;
    public string Label => _label;
    public string Details => _details;

    public Suggestion(string text, string label, string details)
    {
        _text = text;
        _label = label;
        _details = details;
    }
}
