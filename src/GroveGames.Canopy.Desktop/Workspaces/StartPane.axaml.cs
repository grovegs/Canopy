using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Desktop.Workspaces;

// The page of a new tab, where the user picks a project.
public sealed partial class StartPane : UserControl
{
    private ImmutableArray<Project> _recent;

    public event Action<string>? ProjectChosen;
    public event Action<Project>? CopyRequested;
    public event Action<Project>? SwitchRequested;

    public StartPane()
    {
        _recent = [];
        InitializeComponent();
    }

    public void ShowProjects(ImmutableArray<Project> recent)
    {
        _recent = recent;
        Reset("Open your game", "Each tab has its own project, agent and engine.");
        AddAction("Choose folder", true, ChooseFolder);
        RecentTitle.IsVisible = recent.Length > 0;

        foreach (var project in recent)
        {
            var path = new TextBlock { Text = project.Directory, FontSize = 11, TextTrimming = TextTrimming.PrefixCharacterEllipsis };
            path.Classes.Add("secondary");
            var button = CreateButton(new StackPanel { Children = { new TextBlock { Text = project.Name }, path } }, () => ProjectChosen?.Invoke(project.Directory));
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            RecentList.Children.Add(button);
        }
    }

    public void ShowAlreadyOpen(Project project)
    {
        Reset(
            $"{project.Name} is already open",
            "To work on it twice, Canopy makes a second copy on its own git branch, from the last commit. Changes you have not committed stay in the first one.");
        AddAction("Open a copy", true, () => CopyRequested?.Invoke(project));
        AddAction("Go to its tab", false, () => SwitchRequested?.Invoke(project));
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
    }

    private static Button CreateButton(object content, Action action)
    {
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => action();
        return button;
    }

    private void Reset(string title, string text)
    {
        TitleText.Text = title;
        BodyText.Text = text;
        Actions.Children.Clear();
        RecentList.Children.Clear();
        RecentTitle.IsVisible = false;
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

    private async void ChooseFolder()
    {
        var folders = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose your project" });

        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            ProjectChosen?.Invoke(path);
        }
    }
}
