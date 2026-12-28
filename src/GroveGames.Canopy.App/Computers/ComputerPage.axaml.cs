using Avalonia.Controls;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Computers;

// Stands in the place of the tabs while the other computer has not sent them.
public sealed partial class ComputerPage : UserControl
{
    private RemoteComputer? _computer;

    public event Action<RemoteComputer>? RemoveRequested;

    public ComputerPage()
    {
        InitializeComponent();
        RemoveButton.Click += (_, _) => RemoveRequested?.Invoke(_computer!);
    }

    public void Show(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        _computer = computer;
        NameText.Text = computer.Name;
        StatusText.Text = computer.Status switch
        {
            RemoteComputerStatus.Connected or RemoteComputerStatus.Connecting => "Connecting…",
            RemoteComputerStatus.Removed => "This computer was removed there. Connect again with a new link.",
            _ => "It does not answer. It has to be awake with Canopy open, and on the same network as this device. Canopy keeps trying.",
        };
    }
}
