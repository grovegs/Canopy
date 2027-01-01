using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class WaitingBubble : Button
{
    private const string More = "M5,5 L2,8 L5,11 M11,5 L14,8 L11,11 M2,8 H14";
    private const string Less = "M2,5 L5,8 L2,11 M14,5 L11,8 L14,11";
    private const string SendIcon = "M13,3 V9 H3 M6,6 L3,9 L6,12";
    private const string Cross = "M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5";
    private const double MenuWidth = 220;

    private readonly WaitingMessage _message;
    private readonly bool _isTouch;
    private readonly Func<bool> _canSend;
    private readonly Func<bool> _canEdit;
    private readonly string _full;
    private readonly string _line;
    private readonly TextBlock _text;
    private readonly StackPanel _rows;
    private readonly Flyout _flyout;
    private bool _isFull;

    public WaitingMessage Message => _message;

    protected override Type StyleKeyOverride => typeof(Button);

    public event Action<WaitingMessage>? EditRequested;
    public event Action<WaitingMessage>? RemoveRequested;
    public event Action? SendRequested;

    public WaitingBubble(WaitingMessage message, bool isTouch, Func<bool> canSend, Func<bool> canEdit)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(canSend);
        ArgumentNullException.ThrowIfNull(canEdit);

        _message = message;
        _isTouch = isTouch;
        _canSend = canSend;
        _canEdit = canEdit;
        _full = message.Describe();
        _line = Shorten(message);
        _text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        _rows = new StackPanel { Spacing = 2, Width = MenuWidth };
        _flyout = new GrowingFlyout { Content = _rows, Placement = PlacementMode.TopEdgeAlignedRight };
        _flyout.Opening += (_, _) => ShowItems();
        var bubble = new Border { Child = _text };
        bubble.Classes.Add("user");
        Flyout = _flyout;
        Content = bubble;
        Classes.Add("waiting");
        AutomationProperties.SetName(this, $"Waiting: {_line}");
        ShowText();
    }

    public static string Shorten(WaitingMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return string.Join(' ', message.Describe().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _flyout.Hide();
    }

    private void ShowText()
    {
        _text.Text = _isFull ? _full : _line;
        _text.MaxLines = _isFull ? 0 : 1;
        _text.TextWrapping = _isFull ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void ShowItems()
    {
        _flyout.VerticalOffset = _isTouch ? Bounds.Height : 0;
        _rows.Children.Clear();

        if (_isFull)
        {
            Add(Less, "Show less", Turn);
        }
        else if (_line != _full || _text.TextLayout.TextLines.Any(static line => line.HasCollapsed))
        {
            Add(More, "Show full message", Turn);
        }

        if (_canSend())
        {
            Add(SendIcon, "Send now", () => SendRequested?.Invoke());
        }

        Add(Icons.Pen, "Edit", () => EditRequested?.Invoke(_message)).IsEnabled = _canEdit();
        Add(Cross, "Remove", () => RemoveRequested?.Invoke(_message));
    }

    private CommandRow Add(string icon, string label, Action action)
    {
        var row = new CommandRow(icon, label, isPage: false, _isTouch, () =>
        {
            _flyout.Hide();
            action();
        });
        _rows.Children.Add(row);
        return row;
    }

    private void Turn()
    {
        _isFull = !_isFull;
        ShowText();
    }
}
