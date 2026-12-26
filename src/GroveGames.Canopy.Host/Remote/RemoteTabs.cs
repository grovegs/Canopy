using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteTabs
{
    private readonly ImmutableArray<WorkspaceInfo> _tabs;
    private readonly ImmutableArray<RecentProject> _recent;

    public ImmutableArray<WorkspaceInfo> Tabs => _tabs;
    public ImmutableArray<RecentProject> Recent => _recent;

    [JsonConstructor]
    public RemoteTabs(ImmutableArray<WorkspaceInfo> tabs, ImmutableArray<RecentProject> recent)
    {
        _tabs = tabs.IsDefault ? [] : tabs;
        _recent = recent.IsDefault ? [] : recent;
    }
}
