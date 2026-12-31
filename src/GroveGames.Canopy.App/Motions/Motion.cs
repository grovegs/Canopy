using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;

namespace GroveGames.Canopy.App.Motions;

public sealed class Motion
{
    public static readonly AttachedProperty<Motion?> CurrentProperty = AvaloniaProperty.RegisterAttached<Motion, Control, Motion?>("Current", inherits: true);

    private static readonly SplineEasing s_easing = new(0.32, 0.72, 0, 1);

    private readonly TimeProvider _timeProvider;
    private readonly Func<bool> _isAllowed;

    public Motion(TimeProvider timeProvider, Func<bool> isAllowed)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(isAllowed);

        _timeProvider = timeProvider;
        _isAllowed = isAllowed;
    }

    public static Motion? GetCurrent(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);

        return control.GetValue(CurrentProperty);
    }

    public static void SetCurrent(Control control, Motion? motion)
    {
        ArgumentNullException.ThrowIfNull(control);

        control.SetValue(CurrentProperty, motion);
    }

    internal static Motion? Find(Control control)
    {
        return GetCurrent(control) is { } motion && motion._isAllowed() && ElementComposition.GetElementVisual(control) is not null ? motion : null;
    }

    internal static void Appear(Control control, bool isShown, TimeSpan duration)
    {
        var wasShown = control.IsVisible;
        control.IsVisible = isShown;

        if (isShown && !wasShown)
        {
            Find(control)?.Fade(control, 0, 1, duration);
        }
    }

    internal void Fade(Visual visual, float from, float to, TimeSpan duration)
    {
        if (ElementComposition.GetElementVisual(visual) is not { } target)
        {
            return;
        }

        var animation = target.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = duration;
        animation.InsertKeyFrame(0, from);
        animation.InsertKeyFrame(1, to, s_easing);
        target.StartAnimation("Opacity", animation);
    }

    internal void Move(Visual visual, Vector3D from, Vector3D to, TimeSpan duration)
    {
        Animate(visual, "Translation", from, to, duration);
    }

    internal void Resize(Visual visual, double from, double to, TimeSpan duration)
    {
        if (ElementComposition.GetElementVisual(visual) is { } target)
        {
            target.CenterPoint = new Vector3D(visual.Bounds.Width / 2, visual.Bounds.Height / 2, 0);
            Animate(visual, "Scale", new Vector3D(from, from, 1), new Vector3D(to, to, 1), duration);
        }
    }

    internal async Task WaitAsync(Visual visual, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (ElementComposition.GetElementVisual(visual) is { } target)
        {
            await target.Compositor.RequestCompositionBatchCommitAsync().Rendered.WaitAsync(cancellationToken);
        }

        await Task.Delay(duration, _timeProvider, cancellationToken);
    }

    private static void Animate(Visual visual, string property, Vector3D from, Vector3D to, TimeSpan duration)
    {
        if (ElementComposition.GetElementVisual(visual) is not { } target)
        {
            return;
        }

        var animation = target.Compositor.CreateVector3DKeyFrameAnimation();
        animation.Duration = duration;
        animation.InsertKeyFrame(0, from);
        animation.InsertKeyFrame(1, to, s_easing);
        target.StartAnimation(property, animation);
    }
}
