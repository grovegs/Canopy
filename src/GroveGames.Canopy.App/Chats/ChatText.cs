using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatText : SelectableTextBlock
{
    private static readonly Cursor s_hand = new Cursor(StandardCursorType.Hand);

    private readonly List<ChatLink> _links;
    private Uri? _hovered;

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public ChatText()
    {
        _links = [];
        Background = Brushes.Transparent;
        Tapped += OnTapped;
    }

    public void AddLink(int start, int length, Uri address)
    {
        _links.Add(new ChatLink(start, length, address));
    }

    internal Uri? FindLink(Point point)
    {
        if (_links.Count == 0)
        {
            return null;
        }

        var hit = TextLayout.HitTestPoint(point);
        var position = hit.CharacterHit.FirstCharacterIndex;
        return hit.IsInside ? _links.Find(link => link.Contains(position)).Address : null;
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
            ShowLink(FindLink(e.GetPosition(this)));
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

    private void ShowLink(Uri? link)
    {
        if (link == _hovered)
        {
            return;
        }

        _hovered = link;
        ToolTip.SetTip(this, link?.AbsoluteUri);

        if (link is null)
        {
            ClearValue(CursorProperty);
        }
        else
        {
            Cursor = s_hand;
        }
    }

    private async void OnTapped(object? sender, TappedEventArgs e)
    {
        if (SelectionStart == SelectionEnd && FindLink(e.GetPosition(this)) is { } link && TopLevel.GetTopLevel(this) is { } top)
        {
            e.Handled = true;
            await top.Launcher.LaunchUriAsync(link);
        }
    }

    private void OnMenuClosed(object? sender, EventArgs e)
    {
        ((FlyoutBase)sender!).Closed -= OnMenuClosed;
        ClearSelection();
    }
}
