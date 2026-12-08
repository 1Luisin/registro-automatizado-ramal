using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SCMJF.Telefonia.App.Controls;

[TemplatePart(Name = PreviousPresenterPart, Type = typeof(ContentPresenter))]
[TemplatePart(Name = CurrentPresenterPart, Type = typeof(ContentPresenter))]
public sealed class TransitioningContentControl : ContentControl
{
    private const string PreviousPresenterPart = "PART_PreviousContentPresenter";
    private const string CurrentPresenterPart = "PART_CurrentContentPresenter";
    private ContentPresenter? _previousPresenter;
    private ContentPresenter? _currentPresenter;
    private int _transitionVersion;

    static TransitioningContentControl()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(TransitioningContentControl),
            new FrameworkPropertyMetadata(typeof(TransitioningContentControl)));
    }

    public static readonly DependencyProperty PreviousContentProperty =
        DependencyProperty.Register(
            nameof(PreviousContent),
            typeof(object),
            typeof(TransitioningContentControl));

    public object? PreviousContent
    {
        get => GetValue(PreviousContentProperty);
        private set => SetValue(PreviousContentProperty, value);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        if (IsLoaded && oldContent is not null && !ReferenceEquals(oldContent, newContent))
        {
            PreviousContent = oldContent;
        }

        base.OnContentChanged(oldContent, newContent);
        ScheduleTransition();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _previousPresenter = GetTemplateChild(PreviousPresenterPart) as ContentPresenter;
        _currentPresenter = GetTemplateChild(CurrentPresenterPart) as ContentPresenter;
        ScheduleTransition();
    }

    private void ScheduleTransition()
    {
        if (!IsLoaded)
        {
            Loaded -= OnLoaded;
            Loaded += OnLoaded;
            return;
        }

        var version = ++_transitionVersion;
        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(() => RunTransition(version)));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        ScheduleTransition();
    }

    private void RunTransition(int version)
    {
        if (version != _transitionVersion || _currentPresenter is null)
        {
            return;
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            PreviousContent = null;
            _currentPresenter.Opacity = 1;
            return;
        }

        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var currentTranslate = EnsureTranslateTransform(_currentPresenter);
        _currentPresenter.Opacity = 1;
        currentTranslate.X = 0;
        _currentPresenter.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = easing });
        currentTranslate.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = easing });

        if (_previousPresenter is null || PreviousContent is null)
        {
            return;
        }

        var previousTranslate = EnsureTranslateTransform(_previousPresenter);
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(115))
        {
            EasingFunction = easing
        };
        fadeOut.Completed += (_, _) =>
        {
            if (version == _transitionVersion)
            {
                PreviousContent = null;
            }
        };
        _previousPresenter.BeginAnimation(OpacityProperty, fadeOut);
        previousTranslate.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(0, -8, TimeSpan.FromMilliseconds(115)) { EasingFunction = easing });
    }

    private static TranslateTransform EnsureTranslateTransform(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform translate)
        {
            return translate;
        }

        translate = new TranslateTransform();
        element.RenderTransform = translate;
        return translate;
    }
}
