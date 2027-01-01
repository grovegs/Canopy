using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Chats;

internal sealed class SelectionBox : TextBox
{
    private const double MenuWidth = 120;
    private const double Gap = 20;

    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public event Action? Finished;

    public SelectionBox(string text, double lineHeight, Action<string> copy)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(copy);

        var row = new CommandRow(Icons.Copy, "Copy", isPage: false, isTouch: true, () =>
        {
            copy(SelectedText);
            _flyout!.Hide();
            Finished?.Invoke();
        })
        { Focusable = false, Width = MenuWidth };
        _flyout = new GrowingFlyout { Content = row };
        Text = text;
        LineHeight = lineHeight;
        IsReadOnly = true;
        AcceptsReturn = true;
        TextWrapping = TextWrapping.Wrap;
        ContextFlyout = _flyout;
        Classes.Add("selecting");
        AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
    }

    public void Start()
    {
        UpdateLayout();
        Focus();
        SelectAll();
        this.FindDescendantOfType<TextPresenter>()?.RaiseEvent(new FocusChangedEventArgs(GotFocusEvent));
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);

        if (!_flyout.IsOpen)
        {
            Finished?.Invoke();
        }
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        _flyout.Placement = PlacementMode.Top;
        _flyout.VerticalOffset = -Gap;
        _flyout.ShowAt(this);
    }
}
