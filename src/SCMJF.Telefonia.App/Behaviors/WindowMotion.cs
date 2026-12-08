using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SCMJF.Telefonia.App.Behaviors;

public static class WindowMotion
{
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

    private static void OnIsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.Loaded -= OnWindowLoaded;
        window.IsVisibleChanged -= OnWindowVisibilityChanged;
        if (args.NewValue is true)
        {
            Prepare(window);
            window.Loaded += OnWindowLoaded;
            window.IsVisibleChanged += OnWindowVisibilityChanged;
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

    private static void Prepare(Window window)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        window.Opacity = 0;
    }

    private static TransformGroup? PrepareContent(Window window)
    {
        if (window.Content is not FrameworkElement content)
        {
            return null;
        }

        content.RenderTransformOrigin = new Point(0.5, 0.5);
        var transforms = new TransformGroup
        {
            Children =
            {
                new ScaleTransform(0.985, 0.985),
                new TranslateTransform(0, 7)
            }
        };
        content.RenderTransform = transforms;
        return transforms;
    }

    private static void AnimateIn(Window window)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 1;
            return;
        }

        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        window.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = easing });

        var transforms = PrepareContent(window);
        if (transforms is not { Children.Count: >= 2 } ||
            transforms.Children[0] is not ScaleTransform scale ||
            transforms.Children[1] is not TranslateTransform translate)
        {
            return;
        }

        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.985, 1, TimeSpan.FromMilliseconds(210)) { EasingFunction = easing });
        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.985, 1, TimeSpan.FromMilliseconds(210)) { EasingFunction = easing });
        translate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation(7, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = easing });
    }
}
