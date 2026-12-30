using System.Collections.Immutable;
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

    private static readonly ImmutableArray<double> s_branchWidths = [double.PositiveInfinity, 160, 130, 100, 72];

    private readonly WorkspaceInfo _info;
    private readonly FirstFitPanel _choices;
    private string? _repository;
    private string? _branch;

    public ProjectLabel(WorkspaceInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        _info = info;
        _choices = new FirstFitPanel { Background = Brushes.Transparent };
        Child = _choices;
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
        var name = repository.Length > 0 ? repository : branch.Length > 0 ? _info.Name : string.Empty;
        IsVisible = name.Length > 0;

        if (name.Length == 0)
        {
            return;
        }

        if (branch.Length > 0)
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
        ToolTip.SetTip(this, details);
        AutomationProperties.SetName(this, details);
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
