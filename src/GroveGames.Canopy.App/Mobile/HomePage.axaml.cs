using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

public sealed partial class HomePage : UserControl
{
    private static readonly Uri s_download = new("https://github.com/grovegs/Canopy");

    private readonly GameFilter _filter;
    private RemoteComputer? _shown;

    public event Action<RemoteComputer, IWorkspace?>? Chosen;
    public event Action? ComputersRequested;
    public event Action? ConnectChosen;
    public event Action? ExampleChosen;

    public HomePage()
    {
        InitializeComponent();
        _filter = new GameFilter();
        _filter.Changed += ShowTabs;
        FilterHost.Child = _filter;
        ConnectButton.Click += (_, _) => ConnectChosen?.Invoke();
        ExampleButton.Click += (_, _) => ExampleChosen?.Invoke();
        DownloadButton.Click += OnDownloadClick;
        ComputerButton.Click += (_, _) => ComputersRequested?.Invoke();
    }

    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? shown)
    {
        TitleText.IsVisible = Intro.IsVisible = StartActions.IsVisible = shown is null;
        ComputerButton.IsVisible = shown is not null;
        Tabs.Children.Clear();

        if (shown != _shown)
        {
            _shown = shown;
            _filter.Clear();
        }

        if (shown is null)
        {
            _filter.IsVisible = false;
            StatusText.IsVisible = false;
            return;
        }

        ComputerText.Text = shown.Name;
        WaitingDot.IsVisible = computers.Any(computer => computer != shown && ComputerSummary.NeedsAnswer(computer));
        StatusText.Text = ComputerSummary.Describe(shown);
        StatusText.IsVisible = shown.Status != RemoteComputerStatus.Connected || !shown.Workspaces.IsLoaded;

        _filter.Show(shown.Workspaces.IsLoaded ? [.. shown.Workspaces.All.Select(static workspace => workspace.Info.EngineName)] : []);
        ShowTabs();
    }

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

    private void ShowTabs()
    {
        Tabs.Children.Clear();

        if (_shown is not { Workspaces.IsLoaded: true } shown)
        {
            return;
        }

        foreach (var workspace in shown.Workspaces.All)
        {
            if (!_filter.Matches(workspace.Info.EngineName, workspace.State.Title, workspace.Info.Name))
            {
                continue;
            }

            Tabs.Children.Add(CreateTab(workspace, () => Chosen?.Invoke(shown, workspace)));
        }

        if (Tabs.Children.Count == 0 && shown.Workspaces.All.Count > 0)
        {
            var nothing = new TextBlock { Text = "No game matches.", Margin = new Thickness(12, 8) };
            nothing.Classes.Add("secondary");
            Tabs.Children.Add(nothing);
        }

        var open = new TextBlock { Text = "Open a game", FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        open.Classes.Add("secondary");
        Tabs.Children.Add(ListRow.Create(ListRow.AddIcon, open, null, () => Chosen?.Invoke(shown, null)));
    }

    private async void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            await top.Launcher.LaunchUriAsync(s_download);
        }
    }
}
