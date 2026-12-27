using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Computers;

// What the picker of the computers says about one of them.
public static class ComputerSummary
{
    public static string Describe(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        return computer.Status switch
        {
            RemoteComputerStatus.Connected when computer.Workspaces.IsLoaded => DescribeTabs(computer.Workspaces.All),
            RemoteComputerStatus.Connected or RemoteComputerStatus.Connecting => "connecting…",
            RemoteComputerStatus.Removed => "needs a new link",
            _ => "offline",
        };
    }

    public static bool NeedsAnswer(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        return computer.Status == RemoteComputerStatus.Connected && computer.Workspaces.All.Any(static tab => tab.State.NeedsAnswer);
    }

    private static string DescribeTabs(IReadOnlyList<IWorkspace> tabs)
    {
        var waiting = tabs.Count(static tab => tab.State.NeedsAnswer);
        var count = tabs.Count == 1 ? "1 tab" : $"{tabs.Count} tabs";
        return waiting == 0 ? count : $"{count}, {waiting} {(waiting == 1 ? "needs" : "need")} an answer";
    }
}
