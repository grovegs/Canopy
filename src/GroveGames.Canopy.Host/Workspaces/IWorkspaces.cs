using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Workspaces;

// The tabs of one computer. Which one is selected is up to each device that shows them.
public interface IWorkspaces
{
    IReadOnlyList<IWorkspace> All { get; }
    ImmutableArray<RecentProject> Recent { get; }

    event Action? Changed;

    Task<WorkspaceOpenResult> OpenAsync(string directory);

    // Opens a second copy of a project on its own git branch.
    Task<WorkspaceOpenResult> OpenCopyAsync(string directory);

    // Returns false when the tab stays, because its engine asks something first.
    Task<bool> CloseAsync(IWorkspace workspace);
}
