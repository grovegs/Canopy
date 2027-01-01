using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

public sealed partial class HomePage : UserControl
{
    private readonly GameFilter _filter;
    private readonly ConnectionBar _connection;
    private RemoteComputer? _shown;

    public event Action<RemoteComputer, IWorkspace?>? Chosen;
    public event Action? ComputersRequested;
    public event Action? SettingsChosen;

    public HomePage(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        InitializeComponent();
        _connection = new ConnectionBar(timeProvider, hasDetails: true);
        ConnectionHost.Child = _connection;
        _filter = new GameFilter();
        _filter.Changed += ShowTabs;
        FilterHost.Child = _filter;
        SettingsButton.Click += (_, _) => SettingsChosen?.Invoke();
        ComputerButton.Click += (_, _) => ComputersRequested?.Invoke();
    }

    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? shown)
    {
        ComputerButton.IsVisible = shown is not null;
        Tabs.Children.Clear();

        if (shown != _shown)
        {
            _shown = shown;
            _filter.Clear();
        }

        _connection.Show(shown);

        if (shown is null)
        {
            _filter.IsVisible = false;
            return;
        }

        ComputerText.Text = shown.Name;
        WaitingDot.IsVisible = computers.Any(computer => computer != shown && ComputerSummary.NeedsAnswer(computer));
        _filter.Show([.. shown.Workspaces.All.Select(static workspace => workspace.Info.EngineName)]);
        ShowTabs();
    }

    private static string Describe(IWorkspace workspace, bool isLoaded, bool isClosing)
    {
        var state = workspace.State;
        var status = isClosing ? "Closing…" : !isLoaded ? string.Empty : state.NeedsAnswer ? "Needs an answer" : !state.IsWorking ? string.Empty : state.Activity.Length > 0 ? state.Activity : "Working…";
        var name = state.Title == workspace.Info.Name ? workspace.Info.EngineName : workspace.Info.Name;
        return name.Length == 0 || status.Length == 0 ? name + status : $"{name}  ·  {status}";
    }

    private static Button CreateTab(IWorkspace workspace, bool isLoaded, bool isClosing, Action action)
    {
        var state = workspace.State;
        var needsAnswer = isLoaded && !isClosing && state.NeedsAnswer;
        var row = ListRow.Create(workspace.Info.EngineIcon, ListRow.CreateText(state.Title, Describe(workspace, isLoaded, isClosing), needsAnswer), isClosing ? new Spinner { Margin = new Thickness(12, 0, 2, 0) } : CreateDot(needsAnswer, isLoaded && state.IsWorking), action);
        row.IsEnabled = !isClosing;
        return row;
    }

    private static Ellipse CreateDot(bool needsAnswer, bool isWorking)
    {
        var dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = needsAnswer || isWorking };
        dot.Classes.Add(needsAnswer ? "attention" : "working");
        return dot;
    }

    private void ShowTabs()
    {
        Tabs.Children.Clear();

        if (_shown is not { Workspaces.IsKnown: true } shown)
        {
            return;
        }

        foreach (var workspace in shown.Workspaces.All)
        {
            if (!_filter.Matches(workspace.Info.EngineName, workspace.State.Title, workspace.Info.Name))
            {
                continue;
            }

            Tabs.Children.Add(CreateTab(workspace, shown.Workspaces.IsLoaded, shown.Workspaces.IsClosing(workspace), () => Chosen?.Invoke(shown, workspace)));
        }

        if (Tabs.Children.Count == 0 && shown.Workspaces.All.Count > 0)
        {
            var nothing = new TextBlock { Text = "No tab matches.", Margin = new Thickness(12, 8) };
            nothing.Classes.Add("secondary");
            Tabs.Children.Add(nothing);
        }

        var open = new TextBlock { Text = "Open a project", FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        open.Classes.Add("secondary");
        var add = ListRow.Create(ListRow.AddIcon, open, null, () => Chosen?.Invoke(shown, null));
        add.IsEnabled = shown.Workspaces.IsLoaded;
        Tabs.Children.Add(add);
    }
}
