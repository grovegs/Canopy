using Avalonia.Controls;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Desktop.Computers;

// Stands where the tabs of another computer will be.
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
            RemoteComputerStatus.Connected => "Connected. Canopy cannot show its tabs here yet.",
            RemoteComputerStatus.Connecting => "Connecting…",
            RemoteComputerStatus.Removed => "This computer was removed there. Connect again with a new link.",
            _ => "It does not answer. Canopy keeps trying.",
        };
    }
}
