using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Computers;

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
            _ => "cannot be reached",
        };
    }

    public static string Explain(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        return computer.Status switch
        {
            RemoteComputerStatus.Offline => "Make sure that it is awake and that Canopy is open there.\n\nWas Canopy closed and opened again? Then the computer has a new address. Open Canopy here once on the same Wi-Fi or network as the computer. After that it works from anywhere again.",
            RemoteComputerStatus.Removed => "This computer was removed there. Connect again with a new link.",
            _ => string.Empty,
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
