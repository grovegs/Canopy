using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class AttachedFile : Border
{
    private readonly CancellationTokenSource _source;
    private readonly Spinner _waiting;
    private string? _path;

    public string? Path => _path;
    public CancellationToken Removed => _source.Token;

    protected override Type StyleKeyOverride => typeof(Border);

    public event Action<AttachedFile>? RemoveRequested;

    public AttachedFile(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        _source = new CancellationTokenSource();
        var text = new TextBlock { Text = name, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var remove = new Button { Content = Icons.Create(Icons.Cross), Padding = new Avalonia.Thickness(6) };
        remove.Classes.Add("quiet");
        AutomationProperties.SetName(remove, $"Remove {name}");
        remove.Click += (_, _) => RemoveRequested?.Invoke(this);
        _waiting = new Spinner { VerticalAlignment = VerticalAlignment.Center };
        _waiting.Classes.Add("late");
        Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _waiting, text, remove } };
        Classes.Add("file");
        ToolTip.SetTip(this, name);
    }

    public void SetPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _waiting.IsVisible = false;
    }

    public void Cancel()
    {
        _source.Cancel();
    }
}
