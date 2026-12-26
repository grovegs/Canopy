using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.Desktop.Chats;

// A file the user added to the message they are writing.
internal sealed class AttachedFile : Border
{
    private readonly CancellationTokenSource _source;
    private string? _path;

    // Where the agent finds it. Null until it is on the agent's computer.
    public string? Path => _path;
    public CancellationToken Removed => _source.Token;

    protected override Type StyleKeyOverride => typeof(Border);

    public event Action<AttachedFile>? RemoveRequested;

    public AttachedFile(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        _source = new CancellationTokenSource();
        var text = new TextBlock { Text = name, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var remove = new Button { Content = "✕", FontSize = 10, Padding = new Avalonia.Thickness(6, 3) };
        remove.Classes.Add("quiet");
        remove.Click += (_, _) => RemoveRequested?.Invoke(this);
        Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { text, remove } };
        Opacity = 0.5;
        Classes.Add("file");
        ToolTip.SetTip(this, name);
    }

    public void SetPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        Opacity = 1;
    }

    public void Cancel()
    {
        _source.Cancel();
    }
}
