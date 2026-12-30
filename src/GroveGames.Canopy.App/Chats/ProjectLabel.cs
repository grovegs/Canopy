using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ProjectLabel : Decorator
{
    private const string BranchIcon = "M4,5 V11 M12,5 V6 Q12,8 10,8 H4 M4,1 A2,2 0 1 1 4,5 A2,2 0 1 1 4,1 M4,11 A2,2 0 1 1 4,15 A2,2 0 1 1 4,11 M12,1 A2,2 0 1 1 12,5 A2,2 0 1 1 12,1";
    private const double PartSpacing = 10;
    private const double MaxNameWidth = 160;

    private readonly WorkspaceInfo _info;
    private readonly FirstFitPanel _choices;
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

    public void ShowBranch(string branch)
    {
        ArgumentNullException.ThrowIfNull(branch);

        if (_branch == branch)
        {
            return;
        }

        _branch = branch;
        _choices.Children.Clear();

        if (branch.Length > 0)
        {
            _choices.Children.Add(CreateChoice(_info.Name, CreateBranch(Describe(branch))));
            _choices.Children.Add(CreateChoice(_info.Name, CreateBranch(string.Empty)));
        }

        _choices.Children.Add(CreateChoice(_info.Name, null));
        _choices.Children.Add(CreateChoice(string.Empty, null));
        var project = _info.EngineName.Length > 0 ? $"{_info.Name}, {_info.EngineName}" : _info.Name;
        var details = branch.Length == 0 ? project : _info.IsWorktree ? $"{project}\nA separate copy of the project (git worktree) on the branch {branch}" : $"{project}\nGit branch {branch}";
        ToolTip.SetTip(this, details);
        AutomationProperties.SetName(this, details);
    }

    private string Describe(string branch)
    {
        if (!_info.IsWorktree)
        {
            return branch;
        }

        var name = branch[(branch.LastIndexOf('/') + 1)..];
        return name == _info.Name ? "Worktree" : $"Worktree {name}";
    }

    private StackPanel CreateChoice(string name, Control? branch)
    {
        var text = CreateText(name);
        text.MaxWidth = MaxNameWidth;
        var choice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = PartSpacing, ClipToBounds = true, Children = { _info.EngineIcon.Length > 0 ? CreateLabel(_info.EngineIcon, text) : text } };

        if (branch is not null)
        {
            var line = new Border { Width = 1, Height = 12, VerticalAlignment = VerticalAlignment.Center };
            line.Classes.Add("separator");
            choice.Children.Add(line);
            choice.Children.Add(branch);
        }

        return choice;
    }

    private static Control CreateBranch(string text)
    {
        return CreateLabel(BranchIcon, CreateText(text));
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
