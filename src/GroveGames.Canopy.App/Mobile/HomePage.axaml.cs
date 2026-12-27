using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

// What is open on one computer. Its name on top leads to the others.
public sealed partial class HomePage : UserControl
{
    // No workspace means a project that is not open yet.
    public event Action<RemoteComputer, IWorkspace?>? Chosen;
    public event Action? ComputersRequested;
    public event Action? ConnectChosen;

    public HomePage()
    {
        InitializeComponent();
        ConnectButton.Click += (_, _) => ConnectChosen?.Invoke();
        ComputerButton.Click += (_, _) => ComputersRequested?.Invoke();
    }

    // Without a computer the page says how to connect to the first one.
    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? shown)
    {
        TitleText.IsVisible = Intro.IsVisible = ConnectButton.IsVisible = shown is null;
        ComputerButton.IsVisible = shown is not null;
        Tabs.Children.Clear();

        if (shown is null)
        {
            StatusText.IsVisible = false;
            return;
        }

        ComputerText.Text = shown.Name;
        WaitingDot.IsVisible = computers.Any(computer => computer != shown && ComputerSummary.NeedsAnswer(computer));
        StatusText.Text = ComputerSummary.Describe(shown);
        StatusText.IsVisible = shown.Status != RemoteComputerStatus.Connected || !shown.Workspaces.IsLoaded;

        if (!shown.Workspaces.IsLoaded)
        {
            return;
        }

        foreach (var workspace in shown.Workspaces.All)
        {
            Tabs.Children.Add(CreateTab(workspace, () => Chosen?.Invoke(shown, workspace)));
        }

        var open = new TextBlock { Text = "Open a game", FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        open.Classes.Add("secondary");
        Tabs.Children.Add(ListRow.Create(ListRow.AddIcon, open, null, () => Chosen?.Invoke(shown, null)));
    }

    // Says what the user would want to know before opening the tab.
    private static string Describe(IWorkspace workspace)
    {
        var state = workspace.State;
        var status = state.NeedsAnswer ? "Needs an answer" : !state.IsWorking ? string.Empty : state.Activity.Length > 0 ? state.Activity : "Working…";
        var name = state.Title == workspace.Info.Name ? workspace.Info.EngineName : workspace.Info.Name;
        return name.Length == 0 || status.Length == 0 ? name + status : $"{name}  ·  {status}";
    }

    private static Button CreateTab(IWorkspace workspace, Action action)
    {
        var state = workspace.State;
        var dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = state.NeedsAnswer || state.IsWorking };
        dot.Classes.Add(state.NeedsAnswer ? "attention" : "working");
        return ListRow.Create(workspace.Info.EngineIcon, ListRow.CreateText(state.Title, Describe(workspace), state.NeedsAnswer), dot, action);
    }
}
