using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class BranchLabel : Decorator
{
    private const string BranchIcon = "M4,5 V11 M12,5 V6 Q12,8 10,8 H4 M4,1 A2,2 0 1 1 4,5 A2,2 0 1 1 4,1 M4,11 A2,2 0 1 1 4,15 A2,2 0 1 1 4,11 M12,1 A2,2 0 1 1 12,5 A2,2 0 1 1 12,1";

    private readonly TextBlock _text;

    public BranchLabel()
    {
        _text = new TextBlock();
        _text.Classes.Add("secondary");
        Child = new FirstFitPanel { Background = Brushes.Transparent, Children = { CreateLabel(_text), CreateLabel(new TextBlock()), new Control() } };
        VerticalAlignment = VerticalAlignment.Center;
        IsVisible = false;
    }

    public void Show(string branch, bool isWorktree)
    {
        ArgumentNullException.ThrowIfNull(branch);

        IsVisible = branch.Length > 0;
        _text.Text = isWorktree ? $"Worktree {branch[(branch.LastIndexOf('/') + 1)..]}" : branch;
        ToolTip.SetTip(this, isWorktree ? $"A separate copy of the project (git worktree) on the branch {branch}" : $"Git branch {branch}");
    }

    private static Control CreateLabel(TextBlock text)
    {
        var icon = Icons.Create(BranchIcon);
        icon.Classes.Add("secondary");
        var label = Icons.CreateLabel(icon, text);
        label.ClipToBounds = true;
        return label;
    }
}
