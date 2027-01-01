using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Projects;

public sealed class ProjectTab
{
    private readonly string _id;
    private readonly string _project;
    private readonly string _folder;
    private readonly string _directory;
    private readonly string _branch;
    private readonly string _title;
    private readonly bool _hasChanges;
    private readonly DateTimeOffset _changedAt;

    public string Id => _id;
    public string Project => _project;
    public string Folder => _folder;
    public string Directory => _directory;
    public string Branch => _branch;
    public string Title => _title;
    public bool HasChanges => _hasChanges;
    public DateTimeOffset ChangedAt => _changedAt;

    [JsonIgnore]
    public bool HasBranch => _branch.Length > 0;

    [JsonConstructor]
    public ProjectTab(string id, string project, string folder, string directory, string branch, string title, bool hasChanges, DateTimeOffset changedAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(project);

        _id = id;
        _project = project;
        _folder = folder ?? string.Empty;
        _directory = directory ?? string.Empty;
        _branch = branch ?? string.Empty;
        _title = title ?? string.Empty;
        _hasChanges = hasChanges;
        _changedAt = changedAt;
    }

    public ProjectTab Open(Worktree worktree)
    {
        return new ProjectTab(_id, _project, worktree.Folder, worktree.Directory, worktree.Branch, _title, false, _changedAt);
    }

    public ProjectTab Rename(string title, DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(title);

        return new ProjectTab(_id, _project, _folder, _directory, _branch, title, _hasChanges, changedAt);
    }

    public ProjectTab Save(SavedWork work)
    {
        return new ProjectTab(_id, _project, _folder, _directory, work.Branch, _title, work.HasChanges, _changedAt);
    }

    public ProjectTab PutAway()
    {
        return new ProjectTab(_id, _project, string.Empty, string.Empty, _branch, _title, _hasChanges, _changedAt);
    }
}
