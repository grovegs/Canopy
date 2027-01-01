using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class SentMessage : Border
{
    private const string CopyIcon = "M6,6 H13.5 V13.5 H6 Z M3.5,10 H2.5 V2.5 H10 V3.5";
    private const double MenuWidth = 230;
    private const double Gap = 8;

    private readonly string _written;
    private readonly bool _isTouch;
    private readonly Func<bool> _canEdit;
    private readonly ChatText _text;
    private readonly StackPanel _rows;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Border);

    public event Action<string>? EditRequested;

    public SentMessage(string text, bool isTouch, Func<bool> canEdit)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(canEdit);

        _written = WaitingMessage.RemoveFiles(text);
        _isTouch = isTouch;
        _canEdit = canEdit;
        _rows = new StackPanel { Spacing = 2, Width = MenuWidth };
        _flyout = new GrowingFlyout { Content = _rows };
        _flyout.Opening += (_, _) => ShowItems();
        _text = new ChatText { Text = text, TextWrapping = TextWrapping.Wrap, ContextFlyout = _flyout };
        _text.Classes.Add("paragraph");
        ContextFlyout = _flyout;
        Child = _text;
        Classes.Add("user");

        if (isTouch)
        {
            _flyout.Placement = PlacementMode.BottomEdgeAlignedRight;
            _flyout.VerticalOffset = Gap;
            AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
        }
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        _flyout.ShowAt(this);
    }

    private void ShowItems()
    {
        var copied = _text.SelectedText.Length > 0 ? _text.SelectedText : _text.Text!;
        _rows.Children.Clear();
        _rows.Children.Add(new CommandRow(CopyIcon, "Copy", isPage: false, _isTouch, () => Copy(copied)));

        if (_written.Length > 0)
        {
            _rows.Children.Add(new CommandRow(Icons.Pen, "Edit and send again", isPage: false, _isTouch, Edit) { IsEnabled = _canEdit() });
        }
    }

    private async void Copy(string text)
    {
        _flyout.Hide();

        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    private void Edit()
    {
        _flyout.Hide();
        EditRequested?.Invoke(_written);
    }
}
