using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class WaitingRow : Grid
{
    private readonly WaitingMessage _message;

    public WaitingMessage Message => _message;

    public event Action<WaitingMessage>? EditRequested;
    public event Action<WaitingMessage>? RemoveRequested;

    public WaitingRow(WaitingMessage message, bool canEdit)
    {
        ArgumentNullException.ThrowIfNull(message);

        _message = message;
        var line = string.Join(' ', message.Describe().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var text = new TextBlock { Text = line, MaxLines = 1, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var edit = new Button { Content = "Edit", IsEnabled = canEdit };
        var remove = new Button { Content = Icons.Create(Icons.Cross), Padding = new Thickness(8), VerticalAlignment = VerticalAlignment.Center };
        edit.Classes.Add("quiet");
        remove.Classes.Add("quiet");
        AutomationProperties.SetName(remove, "Remove this message");
        ToolTip.SetTip(remove, "Remove");
        edit.Click += (_, _) => EditRequested?.Invoke(_message);
        remove.Click += (_, _) => RemoveRequested?.Invoke(_message);
        SetColumn(edit, 1);
        SetColumn(remove, 2);
        ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto");
        Children.AddRange([text, edit, remove]);
    }
}
