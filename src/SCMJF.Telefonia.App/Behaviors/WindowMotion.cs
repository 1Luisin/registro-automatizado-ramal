using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SCMJF.Telefonia.App.Behaviors;

public static class WindowMotion
{
    private static readonly TimeSpan EntryDuration = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ExitDuration = TimeSpan.FromMilliseconds(150);
    private const double CollapsedScale = 0.95;
    private static readonly ConditionalWeakTable<Window, MotionState> States = new();

    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(WindowMotion),
            new PropertyMetadata(false, OnIsEnabledChanged));

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    public static Task HideAsync(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!window.Dispatcher.CheckAccess())
        {
            return window.Dispatcher.InvokeAsync(() => HideAsync(window)).Task.Unwrap();
        }

        return AnimateOutAsync(window, window.Hide, bypassNextClosing: false);
    }

    private static void OnIsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.Loaded -= OnWindowLoaded;
        window.IsVisibleChanged -= OnWindowVisibilityChanged;
        window.Closing -= OnWindowClosing;
        window.Closed -= OnWindowClosed;
        if (args.NewValue is true)
        {
            Prepare(window);
            window.Loaded += OnWindowLoaded;
            window.IsVisibleChanged += OnWindowVisibilityChanged;
            window.Closing += OnWindowClosing;
            window.Closed += OnWindowClosed;
        }
        else
        {
            States.Remove(window);
        }
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window window)
        {
            AnimateIn(window);
        }
    }

    private static void OnWindowVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Window window && e.NewValue is true && window.IsLoaded)
        {
            Prepare(window);
            AnimateIn(window);
        }
    }

    private static void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (sender is not Window window || e.Cancel || !SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var state = States.GetOrCreateValue(window);
        if (state.BypassNextClosing)
        {
            state.BypassNextClosing = false;
            return;
        }

        e.Cancel = true;
        _ = AnimateOutAsync(window, window.Close, bypassNextClosing: true);
    }

    private static void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is Window window)
        {
            States.Remove(window);
        }
    }

    private static void Prepare(Window window)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 1;
            return;
        }

        window.BeginAnimation(UIElement.OpacityProperty, null);
        window.Opacity = 0;
        var scale = PrepareContent(window, CollapsedScale);
        scale?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private static ScaleTransform? PrepareContent(Window window, double scaleValue)
    {
        if (window.Content is not FrameworkElement content)
        {
            return null;
        }

        content.RenderTransformOrigin = new Point(0.5, 0.5);
        if (content.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform();
            content.RenderTransform = scale;
        }

        scale.ScaleX = scaleValue;
        scale.ScaleY = scaleValue;
        return scale;
    }

    private static void AnimateIn(Window window)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 1;
            return;
        }

        var state = States.GetOrCreateValue(window);
        state.ExitTask = null;
        var easing = CreateEntryEasing();
        window.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, EntryDuration) { EasingFunction = easing });

        var scale = PrepareContent(window, CollapsedScale);
        if (scale is null)
        {
            return;
        }

        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(CollapsedScale, 1, EntryDuration) { EasingFunction = easing });
        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(CollapsedScale, 1, EntryDuration) { EasingFunction = easing });
    }

    private static Task AnimateOutAsync(Window window, Action completion, bool bypassNextClosing)
    {
        if (!window.IsVisible || !SystemParameters.ClientAreaAnimation || !GetIsEnabled(window))
        {
            if (bypassNextClosing)
            {
                States.GetOrCreateValue(window).BypassNextClosing = true;
            }
            completion();
            return Task.CompletedTask;
        }

        var state = States.GetOrCreateValue(window);
        if (state.ExitTask is { IsCompleted: false } running)
        {
            return running;
        }

        var completionSource = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        state.ExitTask = completionSource.Task;
        var easing = CreateExitEasing();
        var fade = new DoubleAnimation(window.Opacity, 0, ExitDuration)
        {
            EasingFunction = easing
        };
        fade.Completed += (_, _) =>
        {
            try
            {
                if (bypassNextClosing)
                {
                    state.BypassNextClosing = true;
                }
                completion();
                completionSource.TrySetResult();
            }
            catch (Exception exception)
            {
                completionSource.TrySetException(exception);
            }
            finally
            {
                state.ExitTask = null;
            }
        };
        window.BeginAnimation(UIElement.OpacityProperty, fade);

        var scale = PrepareContent(window, 1);
        if (scale is not null)
        {
            scale.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1, CollapsedScale, ExitDuration) { EasingFunction = easing });
            scale.BeginAnimation(
                ScaleTransform.ScaleYProperty,
                new DoubleAnimation(1, CollapsedScale, ExitDuration) { EasingFunction = easing });
        }

        return completionSource.Task;
    }

    private static ExponentialEase CreateEntryEasing() => new()
    {
        Exponent = 5,
        EasingMode = EasingMode.EaseOut
    };

    private static ExponentialEase CreateExitEasing() => new()
    {
        Exponent = 3,
        EasingMode = EasingMode.EaseIn
    };

    private sealed class MotionState
    {
        public bool BypassNextClosing { get; set; }
        public Task? ExitTask { get; set; }
    }
}
