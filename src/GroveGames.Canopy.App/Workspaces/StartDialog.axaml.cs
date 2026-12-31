using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

internal sealed partial class StartDialog : UserControl
{
    private const double SheetRadius = 24;
    private const double SheetWidth = 480;
    private const double SheetTitleSize = 20;

    private readonly bool _isTouch;
    private readonly GameFilter _filter;
    private ImmutableArray<RecentProject> _found;
    private string _searched;
    private bool _isBusy;

    public event Action<RecentProject>? ProjectChosen;
    public event Action<RecentProject>? SetupRequested;
    public event Action<ulong>? SwitchRequested;

    public StartDialog(bool isTouch)
    {
        _isTouch = isTouch;
        _found = [];
        _searched = string.Empty;
        InitializeComponent();
        IsVisible = false;
        _filter = new GameFilter();
        _filter.Changed += ShowList;
        FilterHost.Child = _filter;
        CloseButton.Click += (_, _) => Close();
        Shade.PointerPressed += OnShadePressed;

        if (isTouch)
        {
            Card.Margin = default;
            Card.BorderThickness = default;
            TitleText.FontSize = SheetTitleSize;
            Card.Width = double.NaN;
            Card.MaxWidth = SheetWidth;
            Card.CornerRadius = new CornerRadius(SheetRadius, SheetRadius, 0, 0);
            Card.HorizontalAlignment = HorizontalAlignment.Stretch;
            Card.VerticalAlignment = VerticalAlignment.Bottom;
            Actions.Orientation = Orientation.Vertical;
            Actions.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
    }

    public void ShowFound(string directory, ImmutableArray<RecentProject> found)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));

        if (found.IsEmpty)
        {
            Open($"No project in {name}", "Canopy found none here or in the folders inside. The agent can still work there, for example to start a new game.");
            AddAction("Open it anyway", true, () => Choose(new RecentProject(name, directory, string.Empty, string.Empty)));
            AddCancel();
            return;
        }

        Open("Which project?", $"There are {found.Length} in {name}.");
        _searched = directory;
        _found = found;
        _filter.Clear();
        _filter.Show([.. found.Select(static project => project.EngineName)]);
        FilterHost.IsVisible = _filter.IsVisible;
        ListScroller.IsVisible = true;
        ShowList();
    }

    public void ShowAlreadyOpen(RecentProject project, ulong id, string reason, bool canSetUp)
    {
        ArgumentNullException.ThrowIfNull(reason);

        var problem = reason.Length > 0 ? reason : "To work on it in several tabs, it needs a git repository with at least one commit.";
        Open($"{project.Name} is already open", canSetUp ? $"{problem} Git is optional. {GitSetup.Offer}" : problem);

        AddAction("Go to its tab", true, () =>
        {
            Close();
            SwitchRequested?.Invoke(id);
        });

        if (canSetUp)
        {
            AddAction(GitSetup.Label, false, () => SetupRequested?.Invoke(project));
        }

        AddCancel();
    }

    public void ShowMessage(string title, string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        ArgumentNullException.ThrowIfNull(text);

        Open(title, text);
        AddAction("OK", true, () => Close());
    }

    public void ShowSettingUp()
    {
        Open(GitSetup.WorkingLabel, "A large project can take a minute.");
        _isBusy = true;
        CloseButton.IsVisible = false;
    }

    public bool Close()
    {
        if (!IsVisible || _isBusy)
        {
            return false;
        }

        Hide();
        return true;
    }

    public void Hide()
    {
        _isBusy = false;
        _found = [];
        List.Children.Clear();
        IsVisible = false;
    }

    public void SetBottom(double bottom)
    {
        Card.Padding = new Thickness(20, 20, 20, 20 + bottom);
    }

    private void Open(string title, string text)
    {
        Hide();
        TitleText.Text = title;
        BodyText.Text = text;
        Actions.Children.Clear();
        CloseButton.IsVisible = !_isTouch;
        FilterHost.IsVisible = false;
        ListScroller.IsVisible = false;
        NothingText.IsVisible = false;
        IsVisible = true;
        Shade.Focus();
    }

    private void ShowList()
    {
        List.Children.Clear();

        foreach (var project in _found)
        {
            var place = Path.GetRelativePath(_searched, project.Directory);

            if (_filter.Matches(project.EngineName, place))
            {
                List.Children.Add(StartRows.CreateProject(project, place, false, () => Choose(project)));
            }
        }

        NothingText.IsVisible = List.Children.Count == 0;
    }

    private void Choose(RecentProject project)
    {
        Close();
        ProjectChosen?.Invoke(project);
    }

    private void AddCancel()
    {
        if (_isTouch)
        {
            AddAction("Cancel", false, () => Close());
        }
    }

    private void AddAction(string label, bool isPrimary, Action action)
    {
        var button = StartRows.CreateButton(label, action);

        if (isPrimary)
        {
            button.Classes.Add("accent");
        }

        if (_isTouch)
        {
            button.Classes.Add("wide");
            Actions.Children.Add(button);
            return;
        }

        Actions.Children.Insert(isPrimary ? Actions.Children.Count : 0, button);
    }

    private void OnShadePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == Shade)
        {
            Close();
        }
    }
}
