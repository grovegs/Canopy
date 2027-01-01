using System.Collections.Immutable;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Workspaces;

public interface IWorkspaces
{
    IReadOnlyList<IWorkspace> All { get; }
    ImmutableArray<RecentProject> Recent { get; }

    ImmutableArray<GameSize> Sizes { get; }

    event Action? Changed;

    Task<WorkspaceOpenResult> OpenAsync(string directory);

    Task<WorkspaceOpenResult> ReopenAsync(string tabId);

    void AddSize(GameSize size);

    void RemoveSize(GameSize size);

    Task<bool> CloseAsync(IWorkspace workspace);

    Task<bool> DeleteAsync(string tabId);

    Task<string> DescribeWorkAsync(string tabId);

    Task<bool> RemoveFromListAsync(string directory);

    Task<string?> CreateRepositoryAsync(string directory);
}
