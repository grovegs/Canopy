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
    private const string SelectIcon = "M2.5,5 V2.5 H5 M11,2.5 H13.5 V5 M13.5,11 V13.5 H11 M5,13.5 H2.5 V11 M5.5,6 H10.5 M8,6 V11";
    private const double MenuWidth = 200;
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
        _text = new ChatText { Text = text, TextWrapping = TextWrapping.Wrap, ContextFlyout = isTouch ? null : _flyout };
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
        if (Child != _text)
        {
            return;
        }

        e.Handled = true;
        _flyout.ShowAt(this);
    }

    private void ShowItems()
    {
        var copied = _text.SelectedText.Length > 0 ? _text.SelectedText : _text.Text!;
        _rows.Children.Clear();
        _rows.Children.Add(new CommandRow(Icons.Copy, "Copy", isPage: false, _isTouch, () => Copy(copied)));

        if (_isTouch)
        {
            _rows.Children.Add(new CommandRow(SelectIcon, "Select text", isPage: false, _isTouch, Select));
        }

        if (_written.Length > 0)
        {
            _rows.Children.Add(new CommandRow(Icons.Pen, "Edit", isPage: false, _isTouch, Edit) { IsEnabled = _canEdit() });
        }
    }

    private void Select()
    {
        _flyout.Hide();
        var box = new SelectionBox(_text.Text!, _text.LineHeight, Copy);
        box.Finished += () => Child = _text;
        Child = box;
        box.Start();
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
