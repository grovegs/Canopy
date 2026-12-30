using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

public sealed partial class StartPane : UserControl
{
    private readonly string _computerName;
    private readonly GameFilter _filter;
    private ImmutableArray<RecentProject> _recent;
    private bool _isShowingProjects;
    private string? _opening;

    public bool IsShowingProjects => _isShowingProjects;

    public event Action<RecentProject>? ProjectChosen;
    public event Action<RecentProject>? CopyRequested;
    public event Action<ulong>? SwitchRequested;

    public StartPane(string computerName)
    {
        ArgumentNullException.ThrowIfNull(computerName);

        _computerName = computerName;
        _recent = [];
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
            Reset("Open your game", "Each tab has its own project, agent and engine.");
            AddAction("Choose folder", true, ChooseFolder);
        }
        else
        {
            Reset($"Open a game on {_computerName}", recent.Length > 0 ? "It runs there, and you see and control it here." : "Open a project there first. After that you can open it from here too.");
        }

        _isShowingProjects = true;
        RecentTitle.IsVisible = recent.Length > 0;

        _filter.Show([.. recent.Select(static project => project.EngineName)]);
        ShowRecent();
    }

    public void ShowAlreadyOpen(RecentProject project, ulong id)
    {
        Reset(
            $"{project.Name} is already open",
            "To work on it twice, Canopy makes a second copy on its own git branch, from the last commit. Changes you have not committed stay in the first one.");
        AddAction("Open a copy", true, () => CopyRequested?.Invoke(project));
        AddAction("Go to its tab", false, () => SwitchRequested?.Invoke(id));
        AddAction("Back", false, () => ShowProjects(_recent));
    }

    public void ShowMessage(string title, string text)
    {
        Reset(title, text);
        AddAction("Back", true, () => ShowProjects(_recent));
    }

    public void ShowProgress(string title)
    {
        Reset(title, string.Empty);
        Waiting.IsVisible = true;
    }

    public void SetOpening(string? directory)
    {
        if (_opening == directory)
        {
            return;
        }

        _opening = directory;
        RecentList.IsEnabled = directory is null;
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
            if (!_filter.Matches(project.EngineName, project.Name))
            {
                continue;
            }

            var path = new TextBlock { Text = project.Directory, FontSize = 11, TextTrimming = TextTrimming.PrefixCharacterEllipsis };
            path.Classes.Add("secondary");
            var button = CreateButton(CreateText(project, path, project.Directory == _opening), () => Choose(project));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Classes.Add("row");
            RecentList.Children.Add(button);
        }

        NothingText.IsVisible = _recent.Length > 0 && RecentList.Children.Count == 0;
    }

    private void Reset(string title, string text)
    {
        _isShowingProjects = false;
        TitleText.Text = title;
        BodyText.Text = text;
        Waiting.IsVisible = false;
        Actions.Children.Clear();
        RecentList.Children.Clear();
        RecentTitle.IsVisible = false;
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
        var folders = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose your project" });

        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            ProjectChosen?.Invoke(new RecentProject(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)), path, string.Empty, string.Empty));
        }
    }
}
