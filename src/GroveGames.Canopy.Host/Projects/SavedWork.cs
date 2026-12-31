namespace GroveGames.Canopy.Host.Projects;

public readonly struct SavedWork
{
    private readonly string _branch;
    private readonly bool _hasChanges;
    private readonly bool _hasCommits;

    public string Branch => _branch;
    public bool HasChanges => _hasChanges;
    public bool HasCommits => _hasCommits;
    public bool IsEmpty => !_hasChanges && !_hasCommits;

    public SavedWork(string branch, bool hasChanges, bool hasCommits)
    {
        ArgumentException.ThrowIfNullOrEmpty(branch);

        _branch = branch;
        _hasChanges = hasChanges;
        _hasCommits = hasCommits;
    }
}
