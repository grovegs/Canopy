using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Mobile;

// Every computer and what is open on it.
public sealed partial class HomePage : UserControl
{
    private const string AddIcon = "M8,2 V14 M2,8 H14";
    private const string MoreIcon = "M3,8 H3.01 M8,8 H8.01 M13,8 H13.01";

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
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = state.Title, FontSize = 17, TextTrimming = TextTrimming.CharacterEllipsis } } };

        if (Describe(workspace) is { Length: > 0 } details)
        {
            var line = new TextBlock { Text = details, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
            line.Classes.Add(state.NeedsAnswer ? "attention" : "secondary");
            text.Children.Add(line);
        }

        var dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(12, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = state.NeedsAnswer || state.IsWorking };
        dot.Classes.Add(state.NeedsAnswer ? "attention" : "working");
        return CreateRow(workspace.Info.EngineIcon, text, dot, action);
    }

    private static Button CreateRow(string icon, Control text, Control? end, Action action)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 28, Children = { text } };
        Grid.SetColumn(text, 1);

        if (icon.Length > 0)
        {
            var drawing = CreateDrawing(icon, 1.4);
            drawing.Margin = new Thickness(0, 0, 14, 0);
            row.Children.Add(drawing);
        }

        if (end is not null)
        {
            Grid.SetColumn(end, 2);
            row.Children.Add(end);
        }

        var button = new Button { Content = row };
        button.Classes.Add("row");
        button.Click += (_, _) => action();
        return button;
    }

    private static Path CreateDrawing(string data, double thickness)
    {
        var drawing = new Path { Data = Geometry.Parse(data), Width = 20, Height = 20, Stretch = Stretch.Uniform, StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        drawing.Classes.Add("icon");
        return drawing;
    }

    private StackPanel CreateComputer(RemoteComputer computer)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.Classes.Add(computer.Status == RemoteComputerStatus.Connected ? "working" : "offline");
        var status = Describe(computer);
        var name = new TextBlock { Text = status.Length > 0 ? $"{computer.Name}  ·  {status}" : computer.Name, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        name.Classes.Add("secondary");
        var drawing = CreateDrawing(MoreIcon, 2.6);
        (drawing.Width, drawing.Height, drawing.Stretch) = (16, 16, Stretch.None);
        var more = new Button { Content = drawing };
        more.Classes.AddRange(["round", "quiet"]);
        AutomationProperties.SetName(more, $"More about {computer.Name}");
        more.Click += (_, _) => RemoveChosen?.Invoke(computer);
        Grid.SetColumn(name, 1);
        Grid.SetColumn(more, 2);
        var panel = new StackPanel { Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(12, 0, 0, 4), Children = { dot, name, more } } } };

        if (!computer.Workspaces.IsLoaded)
        {
            return panel;
        }

        foreach (var workspace in computer.Workspaces.All)
        {
            panel.Children.Add(CreateTab(workspace, () => Chosen?.Invoke(computer, workspace)));
        }

        var open = new TextBlock { Text = "Open a game", FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        open.Classes.Add("secondary");
        panel.Children.Add(CreateRow(AddIcon, open, null, () => Chosen?.Invoke(computer, null)));
        return panel;
    }
}
