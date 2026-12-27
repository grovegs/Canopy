using System.Collections.Immutable;
using Avalonia.Controls;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Computers;

// Chooses the computer the window shows, and leads to everything about remote access.
public sealed partial class ComputersMenu : UserControl
{
    // Nothing means this computer.
    public event Action<RemoteComputer?>? ComputerChosen;
    public event Action<RemoteComputer>? RemoveChosen;
    public event Action? ConnectChosen;
    public event Action? AccessChosen;

    public ComputersMenu()
    {
        InitializeComponent();
    }

    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? selected, bool isAccessOn)
    {
        Items.Children.Clear();
        AddItem(ThisComputer.Label, string.Empty, selected is null, () => ComputerChosen?.Invoke(null));

        foreach (var computer in computers)
        {
            AddItem(computer.Name, Describe(computer), computer == selected, () => ComputerChosen?.Invoke(computer), () => RemoveChosen?.Invoke(computer));
        }

        Items.Children.Add(new Separator());
        AddItem("Connect to another computer…", string.Empty, false, () => ConnectChosen?.Invoke());
        AddItem($"Allow access to {ThisComputer.LabelInText}…", isAccessOn ? "on" : "off", false, () => AccessChosen?.Invoke());
    }

    private static string Describe(RemoteComputer computer)
    {
        return computer.Status switch
        {
            RemoteComputerStatus.Connected when computer.Workspaces.IsLoaded => DescribeTabs(computer.Workspaces.All),
            RemoteComputerStatus.Connected => "connecting…",
            RemoteComputerStatus.Connecting => "connecting…",
            RemoteComputerStatus.Removed => "needs a new link",
            _ => "offline",
        };
    }

    private static string DescribeTabs(IReadOnlyList<IWorkspace> tabs)
    {
        var waiting = tabs.Count(static tab => tab.State.NeedsAnswer);
        var count = tabs.Count == 1 ? "1 tab" : $"{tabs.Count} tabs";
        return waiting == 0 ? count : $"{count}, {waiting} {(waiting == 1 ? "needs" : "need")} an answer";
    }

    private void AddItem(string label, string state, bool isSelected, Action action, Action? remove = null)
    {
        Items.Children.Add(MenuRow.Create(label, state, isSelected, action, remove));
    }
}
