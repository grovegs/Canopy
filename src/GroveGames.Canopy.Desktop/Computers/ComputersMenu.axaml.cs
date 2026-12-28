using System.Collections.Immutable;
using Avalonia.Controls;
using GroveGames.Canopy.App;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Desktop.Computers;

public sealed partial class ComputersMenu : UserControl
{
    public event Action<RemoteComputer?>? ComputerChosen;
    public event Action<RemoteComputer>? RemoveChosen;
    public event Action? ConnectChosen;
    public event Action? AccessChosen;
    public event Action? SettingsChosen;
    public event Action? AboutChosen;

    public ComputersMenu()
    {
        InitializeComponent();
    }

    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? selected)
    {
        Items.Children.Clear();
        AddItem(ThisComputer.Label, string.Empty, selected is null, () => ComputerChosen?.Invoke(null));

        foreach (var computer in computers)
        {
            AddItem(computer.Name, ComputerSummary.Describe(computer), computer == selected, () => ComputerChosen?.Invoke(computer), () => RemoveChosen?.Invoke(computer));
        }

        Items.Children.Add(new Separator());
        AddItem("Connect to another computer…", string.Empty, false, () => ConnectChosen?.Invoke());
        AddItem($"Use {ThisComputer.LabelInText} from another device…", string.Empty, false, () => AccessChosen?.Invoke());
        Items.Children.Add(new Separator());
        AddItem("Settings…", string.Empty, false, () => SettingsChosen?.Invoke());
        AddItem($"About {ProductName.Value}", AppVersion.Describe(), false, () => AboutChosen?.Invoke());
    }

    private void AddItem(string label, string state, bool isSelected, Action action, Action? remove = null)
    {
        Items.Children.Add(MenuRow.Create(label, state, isSelected, action, remove));
    }
}
