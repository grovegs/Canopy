namespace GroveGames.Canopy.Host.Projects;

public readonly struct Worktree
{
    private readonly string _folder;
    private readonly string _directory;
    private readonly string _branch;

    public string Folder => _folder;
    public string Directory => _directory;
    public string Branch => _branch;

    public Worktree(string folder, string directory, string branch)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(branch);

        _folder = folder;
        _directory = directory;
        _branch = branch;
    }
}
