using Avalonia.Controls;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Computers;

public sealed partial class ComputerPage : UserControl
{
    private RemoteComputer? _computer;

    public event Action<RemoteComputer>? RemoveRequested;

    public ComputerPage()
    {
        InitializeComponent();
        RetryButton.Click += (_, _) => _computer!.TryAgain();
        RemoveButton.Click += (_, _) => RemoveRequested?.Invoke(_computer!);
    }

    public void Show(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        _computer = computer;
        NameText.Text = computer.Name;
        var problem = ComputerSummary.Explain(computer);
        var isOffline = computer.Status == RemoteComputerStatus.Offline;
        StatusText.Text = problem.Length == 0 ? "Connecting…" : isOffline ? $"This computer cannot be reached. {problem}" : problem;
        Waiting.IsVisible = problem.Length == 0;
        RetryButton.IsVisible = isOffline;
        RemoveButton.IsVisible = computer.Status == RemoteComputerStatus.Removed;
    }
}
