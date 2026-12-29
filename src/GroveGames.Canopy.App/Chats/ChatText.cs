using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatText : SelectableTextBlock
{
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public ChatText()
    {
        Background = Brushes.Transparent;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Mouse)
        {
            base.OnPointerPressed(e);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Mouse)
        {
            base.OnPointerMoved(e);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Mouse)
        {
            base.OnPointerReleased(e);
        }
    }

    protected override void OnHolding(HoldingRoutedEventArgs e)
    {
        base.OnHolding(e);

        if (e.HoldingState != HoldingState.Started || e.PointerType == PointerType.Mouse || ContextFlyout is not { } flyout)
        {
            return;
        }

        SelectAll();
        flyout.Closed += OnMenuClosed;
    }

    private void OnMenuClosed(object? sender, EventArgs e)
    {
        ((FlyoutBase)sender!).Closed -= OnMenuClosed;
        ClearSelection();
    }
}
