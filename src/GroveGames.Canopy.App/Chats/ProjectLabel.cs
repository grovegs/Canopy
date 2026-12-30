using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ProjectLabel : Decorator
{
    private const string BranchIcon = "M4,5 V11 M12,5 V6 Q12,8 10,8 H4 M4,1 A2,2 0 1 1 4,5 A2,2 0 1 1 4,1 M4,11 A2,2 0 1 1 4,15 A2,2 0 1 1 4,11 M12,1 A2,2 0 1 1 12,5 A2,2 0 1 1 12,1";
    private const double PartSpacing = 14;
    private const double MaxNameWidth = 160;
    private const double MaxMenuWidth = 300;

    private static readonly ImmutableArray<double> s_branchWidths = [double.PositiveInfinity, 160, 130, 100, 72];

    private readonly WorkspaceInfo _info;
    private readonly FirstFitPanel _choices;
    private readonly Button? _button;
    private readonly StackPanel _menu;
    private string? _repository;
    private string? _branch;

    public ProjectLabel(WorkspaceInfo info, bool isTouch = false)
    {
        ArgumentNullException.ThrowIfNull(info);

        _info = info;
        _choices = new FirstFitPanel { Background = Brushes.Transparent };
        _menu = new StackPanel { Spacing = 10, MaxWidth = MaxMenuWidth, Margin = new Thickness(8, 4) };

        if (isTouch)
        {
            _button = new Button { Content = _choices, Padding = new Thickness(8, 10), Margin = new Thickness(-8, -6), Flyout = new Flyout { Content = _menu, Placement = PlacementMode.TopEdgeAlignedLeft } };
            _button.Classes.Add("quiet");
        }

        Child = _button is null ? _choices : _button;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    public void Show(string repository, string branch)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(branch);

        if (_repository == repository && _branch == branch)
        {
            return;
        }

        _repository = repository;
        _branch = branch;
        _choices.Children.Clear();
        _menu.Children.Clear();
        var name = repository.Length > 0 ? repository : branch.Length > 0 ? _info.Name : string.Empty;
        IsVisible = name.Length > 0;

        if (name.Length == 0)
        {
            return;
        }

        if (branch.Length > 0 && _button is null)
        {
            var shortName = GetShortName(branch);
            _choices.Children.Add(CreateChoice(name, CreateBranch(_info.IsWorktree ? $"Worktree {shortName}" : branch, double.PositiveInfinity)));

            foreach (var width in s_branchWidths)
            {
                _choices.Children.Add(CreateChoice(name, CreateBranch(shortName, width)));
            }
        }

        _choices.Children.Add(CreateChoice(name, null));
        _choices.Children.Add(CreateChoice(string.Empty, null));
        var project = _info.EngineName.Length > 0 ? $"{name}, {_info.EngineName}" : name;
        var details = branch.Length == 0 ? project : _info.IsWorktree ? $"{project}\nA separate copy of the project (git worktree) on the branch {branch}" : $"{project}\nGit branch {branch}";

        if (_button is null)
        {
            ToolTip.SetTip(this, details);
            AutomationProperties.SetName(this, details);
            return;
        }

        AutomationProperties.SetName(_button, details);
        ShowMenu(name, branch);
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
            var note = CreateText("A separate copy of the project (git worktree)");
            note.FontSize = 12;
            note.TextWrapping = TextWrapping.Wrap;
            _menu.Children.Add(note);
        }
    }

    private static string GetShortName(string branch)
    {
        return branch[(branch.LastIndexOf('/') + 1)..];
    }

    private StackPanel CreateChoice(string name, Control? branch)
    {
        var text = CreateText(name);
        text.MaxWidth = MaxNameWidth;
        var choice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = PartSpacing, ClipToBounds = true, Children = { _info.EngineIcon.Length > 0 ? CreateLabel(_info.EngineIcon, text) : text } };

        if (branch is not null)
        {
            choice.Children.Add(branch);
        }

        return choice;
    }

    private static Control CreateBranch(string text, double maxWidth)
    {
        var block = CreateText(text);
        block.MaxWidth = maxWidth;
        return CreateLabel(BranchIcon, block);
    }

    private static TextBlock CreateText(string text)
    {
        var block = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
        block.Classes.Add("secondary");
        return block;
    }

    private static Control CreateLabel(string data, TextBlock text)
    {
        var icon = Icons.Create(data);
        icon.Classes.Add("secondary");
        return Icons.CreateLabel(icon, text);
    }
}
