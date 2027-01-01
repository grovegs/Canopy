using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct RecentTab
{
    private readonly string _id;
    private readonly string _title;
    private readonly DateTimeOffset _changedAt;
    private readonly bool _canDelete;
    private readonly bool _isKept;

    public string Id => _id ?? string.Empty;
    public string Title => _title ?? string.Empty;
    public DateTimeOffset ChangedAt => _changedAt;
    public bool CanDelete => _canDelete;
    public bool IsKept => _isKept;

    [JsonConstructor]
    public RecentTab(string id, string title, DateTimeOffset changedAt, bool canDelete, bool isKept)
    {
        _id = id;
        _title = title;
        _changedAt = changedAt;
        _canDelete = canDelete;
        _isKept = isKept;
    }
}
