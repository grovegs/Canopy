namespace GroveGames.Canopy.Host.Projects;

public readonly struct SavedChat
{
    private readonly string _path;
    private readonly string _title;
    private readonly DateTime _changedAt;

    public string Path => _path;
    public string Title => _title;
    public DateTime ChangedAt => _changedAt;

    public SavedChat(string path, string title, DateTime changedAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(title);

        _path = path;
        _title = title;
        _changedAt = changedAt;
    }
}
