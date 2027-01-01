using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

public sealed partial class StartPane : UserControl
{
    private const double TabIndent = 48;
    private const double TouchWidth = 520;
    private const int MaxTabs = 3;

    private readonly string _computerName;
    private readonly bool _isTouch;
    private readonly HashSet<string> _expanded;
    private readonly GameFilter _filter;
    private ImmutableArray<RecentProject> _recent;
    private string? _opening;

    public event Action<RecentProject>? ProjectChosen;
    public event Action<string>? FolderChosen;
    public event Action<RecentTab>? TabChosen;
    public event Action<RecentTab>? DeleteRequested;
    public event Action<RecentProject>? RemoveRequested;

    public StartPane(string computerName, bool isTouch = false)
    {
        ArgumentNullException.ThrowIfNull(computerName);

        _computerName = computerName;
        _isTouch = isTouch;
        _recent = [];
        _expanded = [];
        InitializeComponent();
        _filter = new GameFilter();
        _filter.Changed += ShowRecent;
        FilterHost.Child = _filter;
        AddButton.IsVisible = computerName.Length == 0;
        AddButton.Click += (_, _) => ChooseFolder();

        if (isTouch)
        {
            Body.Margin = new Thickness(20, 12, 20, 20);
            Body.MaxWidth = TouchWidth;
        }
    }

    public void ShowProjects(ImmutableArray<RecentProject> recent)
    {
        _recent = recent;

        if (_computerName.Length == 0)
        {
            TitleText.Text = "Open a project";
            BodyText.Text = "Each tab has its own agent and engine.";
        }
        else
        {
            TitleText.Text = $"Open a project on {_computerName}";
            BodyText.Text = recent.Length > 0 ? "It runs there, and you see and control it here." : "Add a project there first. After that you can open it from here too.";
        }

        ProjectsTitle.IsVisible = recent.Length > 0;
        Body.VerticalAlignment = _isTouch && recent.Length > 0 ? VerticalAlignment.Top : VerticalAlignment.Center;

        _filter.Show([.. recent.SelectMany(static project => Enumerable.Repeat(project.EngineName, 1 + project.Tabs.Length))]);
        ShowRecent();
    }

    public void SetOpening(string? opening)
    {
        if (_opening == opening)
        {
            return;
        }

        _opening = opening;
        RecentList.IsEnabled = opening is null;
        ShowRecent();
    }

    private void ShowRecent()
    {
        RecentList.Children.Clear();

        foreach (var project in _recent)
        {
            var isMatch = _filter.Matches(project.EngineName, project.Name);
            var tabs = isMatch ? project.Tabs : [.. project.Tabs.Where(tab => _filter.Matches(project.EngineName, tab.Title))];

            if (!isMatch && tabs.IsEmpty)
            {
                continue;
            }

            var button = StartRows.CreateProject(project, project.Directory, project.Directory == _opening, () => Choose(project));
            RecentList.Children.Add(CreateRow(button, Icons.Bin, 14, "Remove from list", $"Remove {project.Name} from list", () => RemoveRequested?.Invoke(project)));

            if (isMatch)
            {
                RecentList.Children.Add(CreateNewTab(project));
            }

            AddTabs(project, tabs);
        }

        NothingText.IsVisible = _recent.Length > 0 && RecentList.Children.Count == 0;
    }

    private void AddTabs(RecentProject project, ImmutableArray<RecentTab> tabs)
    {
        var isExpanded = _expanded.Contains(project.Directory) || tabs.Length <= MaxTabs;

        foreach (var tab in isExpanded ? tabs : tabs[..MaxTabs])
        {
            RecentList.Children.Add(CreateTab(tab));
        }

        if (isExpanded)
        {
            return;
        }

        var more = StartRows.CreateButton(new TextBlock { Text = $"Show all {tabs.Length}", FontSize = 12, Margin = new Thickness(TabIndent, 0, 0, 0) }, () =>
        {
            _expanded.Add(project.Directory);
            ShowRecent();
        });
        more.HorizontalContentAlignment = HorizontalAlignment.Left;
        more.Classes.Add("row");
        RecentList.Children.Add(more);
    }

    private Button CreateNewTab(RecentProject project)
    {
        var button = StartRows.CreateButton(new Panel { Children = { CreateTabIcon(Icons.Plus, 10), new TextBlock { Text = "New tab", FontSize = 13, Margin = new Thickness(TabIndent, 0, 0, 0) } } }, () => Choose(project));
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Classes.Add("row");
        AutomationProperties.SetName(button, $"New tab in {project.Name}");
        return button;
    }

    private static Avalonia.Controls.Shapes.Path CreateTabIcon(string data, double size)
    {
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data), Width = size, Height = size, Margin = new Thickness(TabIndent - 13 - (size / 2), 0, 0, 0), Stretch = Stretch.Uniform, StrokeThickness = 1.2, StrokeJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");
        return icon;
    }

    private Control CreateTab(RecentTab tab)
    {
        var details = new TextBlock { Text = tab.IsKept ? "Its folder is still there" : tab.ChangedAt.LocalDateTime.ToString("MMM d yyyy, HH:mm", CultureInfo.InvariantCulture), FontSize = 11 };
        details.Classes.Add("secondary");
        var text = new StackPanel { Margin = new Thickness(TabIndent, 0, 0, 0), Spacing = 1, Children = { new TextBlock { Text = tab.Title.Length > 0 ? tab.Title : "New chat", FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, details } };
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text } };

        if (tab.CanDelete)
        {
            content.Children.Add(CreateTabIcon(Icons.Branch, 12));
        }

        if (tab.Id == _opening)
        {
            var waiting = new Spinner { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            waiting.Classes.Add("late");
            Grid.SetColumn(waiting, 1);
            content.Children.Add(waiting);
        }

        var open = StartRows.CreateButton(content, () => TabChosen?.Invoke(tab));
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Classes.Add("row");
        return tab.CanDelete ? CreateRow(open, Icons.Cross, 10, "Delete", "Delete " + tab.Title, () => DeleteRequested?.Invoke(tab)) : open;
    }

    private static Grid CreateRow(Button open, string iconData, double size, string tip, string name, Action action)
    {
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(iconData), Width = size, Height = size, Margin = new Thickness((14 - size) / 2), Stretch = Stretch.Uniform, StrokeThickness = 1.2, StrokeJoin = PenLineJoin.Round };
        icon.Classes.Add("icon");
        var button = StartRows.CreateButton(icon, action);
        button.Classes.Add("row");
        button.VerticalAlignment = VerticalAlignment.Stretch;
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, name);
        Grid.SetColumn(button, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { open, button } };
    }

    private void Choose(RecentProject project)
    {
        _filter.Clear();
        ProjectChosen?.Invoke(project);
    }

    private async void ChooseFolder()
    {
        var folders = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder of your project" });

        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            FolderChosen?.Invoke(path);
        }
    }
}
