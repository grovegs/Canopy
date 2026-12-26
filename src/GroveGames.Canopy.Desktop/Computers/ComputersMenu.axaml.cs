using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Desktop.Computers;

// Chooses the computer the window shows, and leads to everything about remote access.
public sealed partial class ComputersMenu : UserControl
{
    // Nothing means this computer.
    public event Action<RemoteComputer?>? ComputerChosen;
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
            AddItem(computer.Name, Describe(computer.Status), computer == selected, () => ComputerChosen?.Invoke(computer));
        }

        Items.Children.Add(new Separator());
        AddItem("Connect to another computer…", string.Empty, false, () => ConnectChosen?.Invoke());
        AddItem($"Allow access to {ThisComputer.LabelInText}…", isAccessOn ? "on" : "off", false, () => AccessChosen?.Invoke());
    }

    internal static string Describe(RemoteComputerStatus status)
    {
        return status switch
        {
            RemoteComputerStatus.Connected => "connected",
            RemoteComputerStatus.Connecting => "connecting…",
            RemoteComputerStatus.Removed => "needs a new link",
            _ => "offline",
        };
    }

    private void AddItem(string label, string state, bool isSelected, Action action)
    {
        var mark = new TextBlock { Text = isSelected ? "✓" : string.Empty, Width = 20 };
        var name = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis };
        var details = new TextBlock { Text = state, Margin = new Avalonia.Thickness(12, 0, 0, 0) };
        details.Classes.Add("secondary");
        Grid.SetColumn(name, 1);
        Grid.SetColumn(details, 2);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { mark, name, details } };
        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Classes.Add("menu");
        button.Click += (_, _) => action();
        Items.Children.Add(button);
    }
}
