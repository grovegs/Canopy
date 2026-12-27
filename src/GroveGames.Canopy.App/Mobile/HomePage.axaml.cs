using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

// Every computer and what is open on it.
public sealed partial class HomePage : UserControl
{
    // No workspace means a project that is not open yet.
    public event Action<RemoteComputer, IWorkspace?>? Chosen;
    public event Action<RemoteComputer>? RemoveChosen;
    public event Action? ConnectChosen;

    public HomePage()
    {
        InitializeComponent();
        ConnectButton.Click += (_, _) => ConnectChosen?.Invoke();
    }

    public void Show(ImmutableArray<RemoteComputer> computers)
    {
        Intro.IsVisible = computers.IsEmpty;
        ConnectButton.Content = computers.IsEmpty ? "Connect to your computer" : "Connect to another computer";
        ConnectButton.Classes.Set("accent", computers.IsEmpty);
        Computers.Children.Clear();

        foreach (var computer in computers)
        {
            Computers.Children.Add(CreateComputer(computer));
        }
    }

    private static string Describe(RemoteComputer computer)
    {
        return computer.Status switch
        {
            RemoteComputerStatus.Connected when computer.Workspaces.IsLoaded => string.Empty,
            RemoteComputerStatus.Connected or RemoteComputerStatus.Connecting => "connecting…",
            RemoteComputerStatus.Removed => "needs a new link",
            _ => "offline",
        };
    }

    private static Control CreateTab(IWorkspace workspace, Action action)
    {
        var (info, state) = (workspace.Info, workspace.State);
        var status = state.NeedsAnswer ? "Needs an answer" : state.IsWorking ? "Working…" : info.EngineName;
        var icon = new Avalonia.Controls.Shapes.Path { Width = 18, Height = 18, Stretch = Stretch.Uniform, StrokeThickness = 1.3, StrokeJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");

        if (info.EngineIcon.Length > 0)
        {
            icon.Data = Geometry.Parse(info.EngineIcon);
        }

        var details = new TextBlock { Text = status.Length > 0 ? $"{info.Name}  ·  {status}" : info.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        details.Classes.Add(state.NeedsAnswer ? "attention" : "secondary");
        var text = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = state.Title, TextTrimming = TextTrimming.CharacterEllipsis }, details } };
        return CreateRow(new DockPanel { Children = { icon, text } }, action);
    }

    private static Button CreateRow(object content, Action action)
    {
        var button = new Button { Content = content, Padding = new Thickness(14, 12), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) => action();
        return button;
    }

    private StackPanel CreateComputer(RemoteComputer computer)
    {
        var state = new TextBlock { Text = Describe(computer), Margin = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center };
        state.Classes.Add("secondary");
        var remove = new Button { Content = "✕", FontSize = 12, Padding = new Thickness(12, 8) };
        remove.Classes.Add("quiet");
        remove.Click += (_, _) => RemoveChosen?.Invoke(computer);
        Grid.SetColumn(state, 1);
        Grid.SetColumn(remove, 2);
        var name = new TextBlock { Text = computer.Name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var panel = new StackPanel { Spacing = 6, Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Children = { name, state, remove } } } };

        if (!computer.Workspaces.IsLoaded)
        {
            return panel;
        }

        foreach (var workspace in computer.Workspaces.All)
        {
            panel.Children.Add(CreateTab(workspace, () => Chosen?.Invoke(computer, workspace)));
        }

        panel.Children.Add(CreateRow("Open a game…", () => Chosen?.Invoke(computer, null)));
        return panel;
    }
}
