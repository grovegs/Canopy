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
    private const int MaxTabs = 3;

    private readonly string _computerName;
    private readonly HashSet<string> _expanded;
    private readonly GameFilter _filter;
    private ImmutableArray<RecentProject> _recent;
    private bool _isShowingProjects;
    private string? _opening;

    public bool IsShowingProjects => _isShowingProjects;

    public event Action<RecentProject>? ProjectChosen;
    public event Action<RecentTab>? TabChosen;
    public event Action<RecentTab>? DeleteRequested;
    public event Action<RecentProject>? RemoveRequested;
    public event Action<ulong>? SwitchRequested;

    public StartPane(string computerName)
    {
        ArgumentNullException.ThrowIfNull(computerName);

        _computerName = computerName;
        _recent = [];
        _expanded = [];
        InitializeComponent();
        _filter = new GameFilter();
        _filter.Changed += ShowRecent;
        FilterHost.Child = _filter;
    }

    public void ShowProjects(ImmutableArray<RecentProject> recent)
    {
        _recent = recent;

        if (_computerName.Length == 0)
        {
            Reset("Open a project", "Each tab has its own agent and engine.");
            AddAction("Add project", true, ChooseFolder);
        }
        else
        {
            Reset($"Open a project on {_computerName}", recent.Length > 0 ? "It runs there, and you see and control it here." : "Add a project there first. After that you can open it from here too.");
        }

        _isShowingProjects = true;
        ProjectsTitle.IsVisible = recent.Length > 0;

        _filter.Show([.. recent.SelectMany(static project => Enumerable.Repeat(project.EngineName, 1 + project.Tabs.Length))]);
        ShowRecent();
    }

    public void ShowAlreadyOpen(RecentProject project, ulong id, string reason)
    {
        Reset(
            $"{project.Name} is already open",
            reason.Length > 0 ? reason : "To work on it in several tabs, it needs a git repository with at least one commit.");
        AddAction("Go to its tab", true, () => SwitchRequested?.Invoke(id));
        AddAction("Back", false, () => ShowProjects(_recent));
    }

    public void ShowMessage(string title, string text)
    {
        Reset(title, text);
        AddAction("Back", true, () => ShowProjects(_recent));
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

    private static Grid CreateText(RecentProject project, TextBlock path, bool isOpening)
    {
        var text = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = project.Name, TextTrimming = TextTrimming.CharacterEllipsis }, path } };
        Grid.SetColumn(text, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { text } };

        if (isOpening)
        {
            var waiting = new Spinner { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            waiting.Classes.Add("late");
            Grid.SetColumn(waiting, 2);
            row.Children.Add(waiting);
        }

        if (project.EngineIcon.Length > 0)
        {
            var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(project.EngineIcon), Width = 16, Height = 16, StrokeThickness = 1.3, StrokeJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            icon.Classes.Add("icon");
            ToolTip.SetTip(icon, project.EngineName);
            row.Children.Add(icon);
        }

        return row;
    }

    private static Button CreateButton(object content, Action action)
    {
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => action();
        return button;
    }

    private void ShowRecent()
    {
        if (!_isShowingProjects)
        {
            return;
        }

        RecentList.Children.Clear();

        foreach (var project in _recent)
        {
            var isMatch = _filter.Matches(project.EngineName, project.Name);
            var tabs = isMatch ? project.Tabs : [.. project.Tabs.Where(tab => _filter.Matches(project.EngineName, tab.Title))];

            if (!isMatch && tabs.IsEmpty)
            {
                continue;
            }

            var path = new TextBlock { Text = project.Directory, FontSize = 11, TextTrimming = TextTrimming.PrefixCharacterEllipsis };
            path.Classes.Add("secondary");
            var button = CreateButton(CreateText(project, path, project.Directory == _opening), () => Choose(project));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Classes.Add("row");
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

        var more = CreateButton(new TextBlock { Text = $"Show all {tabs.Length}", FontSize = 12, Margin = new Thickness(TabIndent, 0, 0, 0) }, () =>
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
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(Icons.Plus), Width = 10, Height = 10, Margin = new Thickness(TabIndent - 19, 0, 9, 0), Stretch = Stretch.Uniform, StrokeThickness = 1.2, VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");
        var button = CreateButton(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = "New tab", FontSize = 13 } } }, () => Choose(project));
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Classes.Add("row");
        AutomationProperties.SetName(button, $"New tab in {project.Name}");
        return button;
    }

    private Control CreateTab(RecentTab tab)
    {
        var details = new TextBlock { Text = tab.IsKept ? "Its folder is still there" : tab.ChangedAt.LocalDateTime.ToString("MMM d yyyy, HH:mm", CultureInfo.InvariantCulture), FontSize = 11 };
        details.Classes.Add("secondary");
        var text = new StackPanel { Margin = new Thickness(TabIndent, 0, 0, 0), Spacing = 1, Children = { new TextBlock { Text = tab.Title.Length > 0 ? tab.Title : "New chat", FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, details } };
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text } };

        if (tab.Id == _opening)
        {
            var waiting = new Spinner { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            waiting.Classes.Add("late");
            Grid.SetColumn(waiting, 1);
            content.Children.Add(waiting);
        }

        var open = CreateButton(content, () => TabChosen?.Invoke(tab));
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Classes.Add("row");
        return tab.CanDelete ? CreateRow(open, Icons.Cross, 10, "Delete", "Delete " + tab.Title, () => DeleteRequested?.Invoke(tab)) : open;
    }

    private static Grid CreateRow(Button open, string iconData, double size, string tip, string name, Action action)
    {
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(iconData), Width = size, Height = size, Margin = new Thickness((14 - size) / 2), Stretch = Stretch.Uniform, StrokeThickness = 1.2, StrokeJoin = PenLineJoin.Round };
        icon.Classes.Add("icon");
        var button = CreateButton(icon, action);
        button.Classes.Add("row");
        button.VerticalAlignment = VerticalAlignment.Stretch;
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, name);
        Grid.SetColumn(button, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { open, button } };
    }

    private void Reset(string title, string text)
    {
        _isShowingProjects = false;
        TitleText.Text = title;
        BodyText.Text = text;
        Actions.Children.Clear();
        RecentList.Children.Clear();
        ProjectsTitle.IsVisible = false;
        NothingText.IsVisible = false;
        _filter.IsVisible = false;
    }

    private void AddAction(string label, bool isPrimary, Action action)
    {
        var button = CreateButton(label, action);

        if (isPrimary)
        {
            button.Classes.Add("accent");
        }

        Actions.Children.Add(button);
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
            ProjectChosen?.Invoke(new RecentProject(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)), path, string.Empty, string.Empty));
        }
    }
}
