using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Tests.Motions;

public sealed class GrowingFlyoutTests
{
    [Theory]
    [InlineData(HorizontalAlignment.Right, VerticalAlignment.Top, PlacementMode.BottomEdgeAlignedRight, true, true)]
    [InlineData(HorizontalAlignment.Center, VerticalAlignment.Top, PlacementMode.BottomEdgeAlignedLeft, false, true)]
    [InlineData(HorizontalAlignment.Center, VerticalAlignment.Bottom, PlacementMode.TopEdgeAlignedLeft, false, false)]
    public Task ShowAt_WithMotion_GrowsFromTheCornerAtTheButton(HorizontalAlignment horizontal, VerticalAlignment vertical, PlacementMode placement, bool isRight, bool isTop)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var content = new Border { Width = 200, Height = 100 };
            var flyout = new GrowingFlyout { Content = content, Placement = placement };
            var button = new Button { Width = 40, Height = 40, Flyout = flyout, HorizontalAlignment = horizontal, VerticalAlignment = vertical };
            var window = new Window { Width = 800, Height = 600, Content = button };
            Motion.SetCurrent(window, new Motion(TimeProvider.System, static () => true));
            window.Show();
            window.CaptureRenderedFrame();

            flyout.ShowAt(button);
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

            var menu = content.FindAncestorOfType<FlyoutPresenter>()!;
            var origin = ElementComposition.GetElementVisual(menu)!.CenterPoint;
            Assert.Equal(isRight ? menu.Bounds.Width - 20 : 20, origin.X);
            Assert.Equal(isTop ? 0 : menu.Bounds.Height, origin.Y);
            flyout.Hide();
            Assert.False(flyout.IsOpen);
            window.Close();
        });
    }
}
