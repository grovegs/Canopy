using System.Collections.Immutable;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Examples;

internal sealed class ExampleWorkspaces : IWorkspaces, IDisposable
{
    private readonly ExampleWorkspace _example;
    private readonly List<IWorkspace> _all;
    private ImmutableArray<GameSize> _sizes;

    public IReadOnlyList<IWorkspace> All => _all;
    public ImmutableArray<RecentProject> Recent => [];
    public ImmutableArray<GameSize> Sizes => _sizes;

    public event Action? Changed;

    public ExampleWorkspaces(TimeProvider timeProvider)
    {
        _example = new ExampleWorkspace(new ExampleGame(timeProvider), timeProvider);
        _all = [_example];
        _sizes = [];
    }

    public Task<WorkspaceOpenResult> OpenAsync(string directory)
    {
        return Task.FromResult(new WorkspaceOpenResult(WorkspaceOpenStatus.Failed, 0));
    }

    public Task<WorkspaceOpenResult> ReopenAsync(string tabId)
    {
        return OpenAsync(tabId);
    }

    public Task<bool> DeleteAsync(string tabId)
    {
        return Task.FromResult(false);
    }

    public Task<bool> RemoveFromListAsync(string directory)
    {
        return Task.FromResult(false);
    }

    public Task<string?> CreateRepositoryAsync(string directory)
    {
        return Task.FromResult<string?>(null);
    }

    public Task<string> DescribeWorkAsync(string tabId)
    {
        return Task.FromResult(string.Empty);
    }

    public void AddSize(GameSize size)
    {
        if (!_sizes.Contains(size))
        {
            _sizes = _sizes.Add(size);
        }
    }

    public void RemoveSize(GameSize size)
    {
        _sizes = _sizes.Remove(size);
    }

    public Task<bool> CloseAsync(IWorkspace workspace)
    {
        _all.Clear();
        Changed?.Invoke();
        return Task.FromResult(true);
    }

    public void Dispose()
    {
        _example.Dispose();
    }
}
