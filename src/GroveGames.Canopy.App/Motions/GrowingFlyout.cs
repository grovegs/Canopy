using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace GroveGames.Canopy.App.Motions;

internal sealed class GrowingFlyout : Flyout
{
    private static readonly TimeSpan s_fading = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan s_growing = TimeSpan.FromMilliseconds(250);

    public void OpenUpwardsOverButton(double edge)
    {
        Placement = PlacementMode.Custom;
        CustomPopupPlacementCallback = placement =>
        {
            var left = placement.Target.TranslatePoint(default, TopLevel.GetTopLevel(placement.Target)!)?.X ?? 0;
            var last = TopLevel.GetTopLevel(placement.Target)!.ClientSize.Width - edge - placement.PopupSize.Width;
            placement.Anchor = PopupAnchor.TopLeft;
            placement.Gravity = PopupGravity.TopRight;
            placement.ConstraintAdjustment = PopupPositionerConstraintAdjustment.None;
            placement.Offset = new Point(Math.Max(edge, Math.Min(left, last)) - left, placement.Target.Bounds.Height);
        };
        Opened += (_, _) => Target?.Opacity = 0;
        Closed += (_, _) => Target?.Opacity = 1;
    }

    protected override void OnOpened()
    {
        base.OnOpened();

        if (Target is not { } button || Popup.Child is not { } menu || Motion.Find(button) is not { } motion)
        {
            return;
        }

        motion.Fade(menu, 0, 1, s_fading);
        motion.Resize(menu, default, Overlay.SmallMenuScale, 1, s_growing);
        Dispatcher.UIThread.Post(() => GrowFrom(button, menu), DispatcherPriority.Loaded);
    }

    private static void GrowFrom(Control button, Control menu)
    {
        if (TopLevel.GetTopLevel(button) is null || TopLevel.GetTopLevel(menu) is null || ElementComposition.GetElementVisual(menu) is not { } visual)
        {
            return;
        }

        var center = menu.PointToClient(button.PointToScreen(new Rect(button.Bounds.Size).Center));
        visual.CenterPoint = new Vector3D(Math.Clamp(center.X, 0, menu.Bounds.Width), Math.Clamp(center.Y, 0, menu.Bounds.Height), 0);
    }
}
