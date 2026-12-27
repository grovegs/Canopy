using System.Collections.Immutable;
using Avalonia.Controls;
using GroveGames.Canopy.App;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.Host.Remote;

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
            AddItem(computer.Name, ComputerSummary.Describe(computer), computer == selected, () => ComputerChosen?.Invoke(computer), () => RemoveChosen?.Invoke(computer));
        }

        Items.Children.Add(new Separator());
        AddItem("Connect to another computer…", string.Empty, false, () => ConnectChosen?.Invoke());
        AddItem($"Allow access to {ThisComputer.LabelInText}…", isAccessOn ? "on" : "off", false, () => AccessChosen?.Invoke());
    }

    private void AddItem(string label, string state, bool isSelected, Action action, Action? remove = null)
    {
        Items.Children.Add(MenuRow.Create(label, state, isSelected, action, remove));
    }
}
