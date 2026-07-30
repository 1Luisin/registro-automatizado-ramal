using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SCMJF.Telefonia.App.Behaviors;

/// <summary>
/// Adds animated mouse-wheel scrolling without replacing the native
/// <see cref="ScrollViewer"/>. The native viewer therefore keeps keyboard,
/// scrollbar, touch and virtualization behavior.
/// </summary>
public static class SmoothScrollBehavior
{
    private const double DefaultLineHeight = 20d;
    private const double BoundaryTolerance = 0.5d;
    private static readonly Duration DefaultDuration = new(TimeSpan.FromMilliseconds(165));

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(SmoothScrollBehavior),
        new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty AnimatedVerticalOffsetProperty =
        DependencyProperty.RegisterAttached(
            "AnimatedVerticalOffset",
            typeof(double),
            typeof(SmoothScrollBehavior),
            new PropertyMetadata(0d, OnAnimatedVerticalOffsetChanged));

    private static readonly DependencyProperty AnimatedHorizontalOffsetProperty =
        DependencyProperty.RegisterAttached(
            "AnimatedHorizontalOffset",
            typeof(double),
            typeof(SmoothScrollBehavior),
            new PropertyMetadata(0d, OnAnimatedHorizontalOffsetChanged));

    private static readonly DependencyProperty VerticalTargetProperty = DependencyProperty.RegisterAttached(
        "VerticalTarget",
        typeof(double),
        typeof(SmoothScrollBehavior),
        new PropertyMetadata(double.NaN));

    private static readonly DependencyProperty HorizontalTargetProperty = DependencyProperty.RegisterAttached(
        "HorizontalTarget",
        typeof(double),
        typeof(SmoothScrollBehavior),
        new PropertyMetadata(double.NaN));

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    private static void OnIsEnabledChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not ScrollViewer viewer)
        {
            return;
        }

        if ((bool)args.NewValue)
        {
            viewer.PreviewMouseWheel += OnPreviewMouseWheel;
            viewer.PreviewMouseLeftButtonDown += OnDirectInputStarted;
            viewer.PreviewKeyDown += OnDirectInputStarted;
            viewer.PreviewTouchDown += OnDirectInputStarted;
            viewer.Unloaded += OnViewerUnloaded;
            return;
        }

        viewer.PreviewMouseWheel -= OnPreviewMouseWheel;
        viewer.PreviewMouseLeftButtonDown -= OnDirectInputStarted;
        viewer.PreviewKeyDown -= OnDirectInputStarted;
        viewer.PreviewTouchDown -= OnDirectInputStarted;
        viewer.Unloaded -= OnViewerUnloaded;
        CancelAnimations(viewer);
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs args)
    {
        if (args.Handled || sender is not ScrollViewer eventViewer || args.Delta == 0)
        {
            return;
        }

        var axis = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
            ? ScrollAxis.Horizontal
            : ScrollAxis.Vertical;
        var direction = -Math.Sign(args.Delta);
        var source = args.OriginalSource as DependencyObject ?? eventViewer;
        var target = FindScrollTarget(source, axis, direction);
        if (target is null)
        {
            return;
        }

        var movement = CalculateWheelMovement(target, args.Delta, axis);
        if (Math.Abs(movement) < double.Epsilon)
        {
            return;
        }

        Animate(target, axis, movement);
        args.Handled = true;
    }

    private static void OnDirectInputStarted(object? sender, RoutedEventArgs args)
    {
        if (sender is ScrollViewer viewer)
        {
            CancelAnimations(viewer);
        }
    }

    private static void OnViewerUnloaded(object sender, RoutedEventArgs args)
    {
        if (sender is ScrollViewer viewer)
        {
            CancelAnimations(viewer);
        }
    }

    private static ScrollViewer? FindScrollTarget(
        DependencyObject source,
        ScrollAxis axis,
        double movement)
    {
        for (DependencyObject? current = source; current is not null; current = GetParent(current))
        {
            if (current is ScrollViewer viewer &&
                GetIsEnabled(viewer) &&
                CanScroll(viewer, axis, movement))
            {
                return viewer;
            }
        }

        return null;
    }

    private static DependencyObject? GetParent(DependencyObject element)
    {
        if (element is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var visualParent = VisualTreeHelper.GetParent(element);
            if (visualParent is not null)
            {
                return visualParent;
            }
        }

        return element switch
        {
            FrameworkContentElement contentElement =>
                contentElement.Parent ?? contentElement.TemplatedParent,
            FrameworkElement frameworkElement =>
                frameworkElement.Parent ?? frameworkElement.TemplatedParent,
            _ => LogicalTreeHelper.GetParent(element)
        };
    }

    private static bool CanScroll(ScrollViewer viewer, ScrollAxis axis, double movement)
    {
        var maximum = GetMaximumOffset(viewer, axis);
        if (maximum <= BoundaryTolerance)
        {
            return false;
        }

        var current = GetCurrentOffset(viewer, axis);
        return movement < 0d
            ? current > BoundaryTolerance
            : current < maximum - BoundaryTolerance;
    }

    private static double CalculateWheelMovement(
        ScrollViewer viewer,
        int wheelDelta,
        ScrollAxis axis)
    {
        var lines = SystemParameters.WheelScrollLines;
        if (lines == 0)
        {
            return 0d;
        }

        var viewport = axis == ScrollAxis.Vertical
            ? viewer.ViewportHeight
            : viewer.ViewportWidth;
        var distancePerDetent = lines < 0
            ? Math.Max(DefaultLineHeight, viewport * 0.88d)
            : Math.Max(DefaultLineHeight, lines * DefaultLineHeight);

        if (viewport > 0d && !double.IsInfinity(viewport))
        {
            distancePerDetent = Math.Min(distancePerDetent, viewport * 0.88d);
        }

        return -(wheelDelta / 120d) * distancePerDetent;
    }

    private static void Animate(ScrollViewer viewer, ScrollAxis axis, double movement)
    {
        var maximum = GetMaximumOffset(viewer, axis);
        var current = GetCurrentOffset(viewer, axis);
        var pendingTarget = GetPendingTarget(viewer, axis);
        var startingTarget = double.IsNaN(pendingTarget) ? current : pendingTarget;
        var target = Math.Clamp(startingTarget + movement, 0d, maximum);

        if (Math.Abs(target - current) <= BoundaryTolerance)
        {
            ScrollTo(viewer, axis, target);
            SetPendingTarget(viewer, axis, double.NaN);
            return;
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            CancelAnimation(viewer, axis, current);
            ScrollTo(viewer, axis, target);
            SetPendingTarget(viewer, axis, double.NaN);
            return;
        }

        var animatedProperty = axis == ScrollAxis.Vertical
            ? AnimatedVerticalOffsetProperty
            : AnimatedHorizontalOffsetProperty;

        SetPendingTarget(viewer, axis, target);
        viewer.BeginAnimation(animatedProperty, null);
        viewer.SetValue(animatedProperty, current);

        var animation = new DoubleAnimation(current, target, DefaultDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };

        animation.Completed += (_, _) =>
        {
            var pendingTarget = GetPendingTarget(viewer, axis);
            if (double.IsNaN(pendingTarget) ||
                Math.Abs(pendingTarget - target) > BoundaryTolerance)
            {
                return;
            }

            viewer.BeginAnimation(animatedProperty, null);
            viewer.SetValue(animatedProperty, target);
            SetPendingTarget(viewer, axis, double.NaN);
        };

        viewer.BeginAnimation(animatedProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private static void CancelAnimations(ScrollViewer viewer)
    {
        CancelAnimation(viewer, ScrollAxis.Vertical, viewer.VerticalOffset);
        CancelAnimation(viewer, ScrollAxis.Horizontal, viewer.HorizontalOffset);
    }

    private static void CancelAnimation(ScrollViewer viewer, ScrollAxis axis, double current)
    {
        var property = axis == ScrollAxis.Vertical
            ? AnimatedVerticalOffsetProperty
            : AnimatedHorizontalOffsetProperty;

        viewer.BeginAnimation(property, null);
        viewer.SetValue(property, current);
        SetPendingTarget(viewer, axis, double.NaN);
    }

    private static double GetMaximumOffset(ScrollViewer viewer, ScrollAxis axis)
    {
        var extent = axis == ScrollAxis.Vertical ? viewer.ExtentHeight : viewer.ExtentWidth;
        var viewport = axis == ScrollAxis.Vertical ? viewer.ViewportHeight : viewer.ViewportWidth;
        return Math.Max(0d, extent - viewport);
    }

    private static double GetCurrentOffset(ScrollViewer viewer, ScrollAxis axis) =>
        axis == ScrollAxis.Vertical ? viewer.VerticalOffset : viewer.HorizontalOffset;

    private static double GetPendingTarget(ScrollViewer viewer, ScrollAxis axis) =>
        (double)viewer.GetValue(axis == ScrollAxis.Vertical
            ? VerticalTargetProperty
            : HorizontalTargetProperty);

    private static void SetPendingTarget(ScrollViewer viewer, ScrollAxis axis, double value) =>
        viewer.SetValue(
            axis == ScrollAxis.Vertical ? VerticalTargetProperty : HorizontalTargetProperty,
            value);

    private static void ScrollTo(ScrollViewer viewer, ScrollAxis axis, double offset)
    {
        if (axis == ScrollAxis.Vertical)
        {
            viewer.ScrollToVerticalOffset(offset);
        }
        else
        {
            viewer.ScrollToHorizontalOffset(offset);
        }
    }

    private static void OnAnimatedVerticalOffsetChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is ScrollViewer viewer && args.NewValue is double offset)
        {
            viewer.ScrollToVerticalOffset(offset);
        }
    }

    private static void OnAnimatedHorizontalOffsetChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is ScrollViewer viewer && args.NewValue is double offset)
        {
            viewer.ScrollToHorizontalOffset(offset);
        }
    }

    private enum ScrollAxis
    {
        Vertical,
        Horizontal
    }
}
