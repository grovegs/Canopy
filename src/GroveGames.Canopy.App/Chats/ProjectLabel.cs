using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Workspaces;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ProjectLabel : Decorator
{
    private const double PartSpacing = 14;
    private const double IconSize = 16;
    private const double MaxNameWidth = 160;
    private const double MaxMenuWidth = 300;

    private readonly WorkspaceInfo _info;
    private readonly FirstFitPanel _choices;
    private readonly Button? _button;
    private readonly StackPanel _menu;
    private readonly FirstFitPanel _setupChoices;
    private readonly Button _setup;
    private Control? _shortest;
    private string? _repository;
    private string? _branch;
    private bool _isKnown;
    private bool _isSettingUp;

    public double NeededWidth => IsVisible && _shortest is not null ? _shortest.DesiredSize.Width : 0;

    public event Action? SetupRequested;

    public ProjectLabel(WorkspaceInfo info, bool isTouch = false)
    {
        ArgumentNullException.ThrowIfNull(info);

        _info = info;
        _choices = new FirstFitPanel { Background = Brushes.Transparent };
        _menu = new StackPanel { Spacing = 10, MaxWidth = MaxMenuWidth, Margin = new Thickness(8) };

        if (isTouch)
        {
            var flyout = new GrowingFlyout { Content = _menu, Placement = PlacementMode.TopEdgeAlignedLeft };
            flyout.OpenUpwardsOverButton(PaneLayout.TouchEdge);
            _button = new Button { Content = _choices, Padding = new Thickness(8, 10), Margin = new Thickness(-8, -6), Flyout = flyout };
            _button.Classes.Add("quiet");
        }

        _setupChoices = new FirstFitPanel();
        _setup = new Button { Content = _setupChoices, Padding = new Thickness(8, isTouch ? 10 : 4), Margin = new Thickness(-8, isTouch ? -6 : -4) };
        _setup.Classes.Add("quiet");
        _setup.Click += (_, _) => SetupRequested?.Invoke();
        Child = _button is null ? _choices : _button;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    public void Show(string repository, string branch, bool isKnown = true)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(branch);

        if (_repository == repository && _branch == branch && _isKnown == isKnown)
        {
            return;
        }

        _repository = repository;
        _branch = branch;
        _isKnown = isKnown;
        _choices.Children.Clear();
        _setupChoices.Children.Clear();
        _menu.Children.Clear();
        _shortest = null;
        var name = repository.Length > 0 ? repository : branch.Length > 0 ? _info.Name : string.Empty;
        IsVisible = name.Length > 0 || isKnown;
        Child = name.Length == 0 ? _setup : _button is null ? _choices : _button;

        if (name.Length == 0)
        {
            if (isKnown)
            {
                ShowSetup();
            }

            return;
        }

        if (branch.Length > 0 && _button is null)
        {
            _choices.Children.Add(CreateChoice(name, CreateBranch(branch, double.PositiveInfinity)));
            _choices.Children.Add(CreateChoice(name, Icons.CreateLabel(CreateIcon(Icons.Branch), new TextBlock { IsVisible = false })));
        }

        _shortest = _choices.Children.Count > 0 ? _choices.Children[^1] : null;
        _choices.Children.Add(CreateName(name));
        _shortest ??= _choices.Children[^1];
        var project = _info.EngineName.Length > 0 ? $"{name}, {_info.EngineName}" : name;
        var details = branch.Length == 0 ? project : _info.IsWorktree ? $"{project}\nThis tab has its own copy of the project, on the branch {branch}" : $"{project}\nGit branch {branch}";

        SetDetails(details);
        ShowMenu(name, branch);
    }

    public void SetSettingUp(bool isSettingUp)
    {
        _isSettingUp = isSettingUp;
        _setup.IsEnabled = !isSettingUp;

        if (_setupChoices.Children.Count > 0)
        {
            _setupChoices.Children.Clear();
            ShowSetup();
        }
    }

    private void ShowSetup()
    {
        var label = _isSettingUp ? GitSetup.WorkingLabel : GitSetup.Label;
        _setupChoices.Children.Add(CreateLabel(Icons.Branch, CreateText(label)));
        _setupChoices.Children.Add(CreateLabel(Icons.Branch, new TextBlock { IsVisible = false }));
        _shortest = _setupChoices.Children[^1];
        ToolTip.SetTip(this, _button is null ? GitSetup.Benefit : null);
        AutomationProperties.SetName(this, string.Empty);
        AutomationProperties.SetName(_setup, label);
    }

    private void SetDetails(string details)
    {
        if (_button is not null)
        {
            AutomationProperties.SetName(_button, details);
            return;
        }

        ToolTip.SetTip(this, details);
        AutomationProperties.SetName(this, details);
    }

    private void ShowMenu(string name, string branch)
    {
        _menu.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap });

        if (_info.EngineName.Length > 0)
        {
            _menu.Children.Add(_info.EngineIcon.Length > 0 ? CreateLabel(_info.EngineIcon, CreateText(_info.EngineName)) : CreateText(_info.EngineName));
        }

        if (branch.Length == 0)
        {
            return;
        }

        _menu.Children.Add(CreateBranch(branch, MaxMenuWidth - 30));

        if (_info.IsWorktree)
        {
            _menu.Children.Add(CreateNote("This tab has its own copy of the project"));
        }
    }

    private static TextBlock CreateNote(string text)
    {
        var note = CreateText(text);
        note.FontSize = 12;
        note.TextWrapping = TextWrapping.Wrap;
        return note;
    }

    private StackPanel CreateChoice(string name, Control branch)
    {
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = PartSpacing, ClipToBounds = true, Children = { CreateName(name), branch } };
    }

    private DockPanel CreateName(string name)
    {
        var text = CreateText(name);
        text.MaxWidth = MaxNameWidth;
        var panel = new DockPanel { HorizontalSpacing = 8, ClipToBounds = true };

        if (_info.EngineIcon.Length > 0)
        {
            panel.Children.Add(CreateIcon(_info.EngineIcon));
        }

        panel.Children.Add(text);
        return panel;
    }

    private static Control CreateBranch(string text, double maxWidth)
    {
        var block = CreateText(text);
        block.MaxWidth = maxWidth;
        return CreateLabel(Icons.Branch, block);
    }

    private static TextBlock CreateText(string text)
    {
        var block = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
        block.Classes.Add("secondary");
        return block;
    }

    private static Control CreateLabel(string data, TextBlock text)
    {
        return Icons.CreateLabel(CreateIcon(data), text);
    }

    private static Path CreateIcon(string data)
    {
        var icon = Icons.Create(data);
        icon.Width = icon.Height = IconSize;
        icon.Classes.Add("secondary");
        return icon;
    }
}
