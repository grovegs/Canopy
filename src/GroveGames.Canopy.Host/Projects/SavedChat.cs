using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Projects;

public readonly struct SavedChat
{
    private readonly string _id;
    private readonly string _title;
    private readonly DateTime _changedAt;

    public string Id => _id;
    public string Title => _title;
    public DateTime ChangedAt => _changedAt;

    [JsonConstructor]
    public SavedChat(string id, string title, DateTime changedAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(title);

        _id = id;
        _title = title;
        _changedAt = changedAt;
    }
}
