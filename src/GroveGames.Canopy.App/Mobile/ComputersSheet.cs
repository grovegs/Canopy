using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.Host.Remote;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Mobile;

internal sealed class ComputersSheet : StackPanel
{
    private const string SelectedIcon = "M2,8.5 L6,12.5 L14,4";
    private const string MoreIcon = "M3,8 H3.01 M8,8 H8.01 M13,8 H13.01";

    public event Action<RemoteComputer>? Chosen;
    public event Action<RemoteComputer>? RemoveChosen;
    public event Action? ConnectChosen;
    public event Action? PrivacyChosen;

    public void Show(ImmutableArray<RemoteComputer> computers, RemoteComputer? shown)
    {
        Children.Clear();

        foreach (var computer in computers)
        {
            Children.Add(CreateComputer(computer, computer == shown));
        }

        var connect = new TextBlock { Text = "Connect to another computer", FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        connect.Classes.Add("secondary");
        Children.Add(ListRow.Create(ListRow.AddIcon, connect, null, () => ConnectChosen?.Invoke()));
        var privacy = new Button { Content = "Privacy", Margin = new Thickness(4, 0) };
        privacy.Classes.Add("quiet");
        privacy.Click += (_, _) => PrivacyChosen?.Invoke();
        Children.Add(privacy);
    }

    private Grid CreateComputer(RemoteComputer computer, bool isShown)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(6, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.Classes.Add(ComputerSummary.NeedsAnswer(computer) ? "attention" : computer.Status == RemoteComputerStatus.Connected ? "working" : "offline");
        var text = ListRow.CreateText(computer.Name, ComputerSummary.Describe(computer), ComputerSummary.NeedsAnswer(computer));
        var mark = CreateDrawing(SelectedIcon, 2);
        mark.IsVisible = isShown;
        Grid.SetColumn(text, 1);
        Grid.SetColumn(mark, 2);
        var row = ListRow.Create(string.Empty, new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { dot, text, mark } }, null, () => Chosen?.Invoke(computer));
        var more = new Button { Content = CreateDrawing(MoreIcon, 2.6), VerticalAlignment = VerticalAlignment.Center };
        more.Classes.AddRange(["round", "quiet"]);
        AutomationProperties.SetName(more, $"More about {computer.Name}");
        more.Click += (_, _) => RemoveChosen?.Invoke(computer);
        Grid.SetColumn(more, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { row, more } };
    }

    private static Path CreateDrawing(string data, double thickness)
    {
        var drawing = new Path { Data = Geometry.Parse(data), Width = 16, Height = 16, StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        drawing.Classes.Add("icon");
        return drawing;
    }
}
