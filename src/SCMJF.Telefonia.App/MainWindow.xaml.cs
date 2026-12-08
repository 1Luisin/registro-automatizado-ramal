using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using SCMJF.Telefonia.App.Behaviors;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.ViewModels;
using Forms = System.Windows.Forms;

namespace SCMJF.Telefonia.App;

public partial class MainWindow : Window
{
    private static readonly Size PreferredStartupSize = new(1360, 850);
    private const double PreferredMinWidth = 1060;
    private const double PreferredMinHeight = 680;
    private const double WorkAreaMargin = 8;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        DpiChanged += (_, _) => ScheduleEnsureVisibleOnCurrentMonitor();
        StateChanged += (_, _) =>
        {
            UpdateCaptionState();
            var minimizeToTray = DataContext is MainViewModel { MinimizeToTray: true };
            var lifecycleAction = MainWindowLifecyclePolicy.Evaluate(
                MainWindowLifecycleTrigger.StateChanged,
                WindowState,
                minimizeToTray);

            if (lifecycleAction == MainWindowLifecycleAction.Hide)
            {
                Hide();
                return;
            }

            if (WindowState == WindowState.Normal)
            {
                ScheduleEnsureVisibleOnCurrentMonitor();
            }
        };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        UpdateCaptionState();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindowAppearance.ApplyMainWindowShadow(new WindowInteropHelper(this).Handle);
        var workArea = GetCurrentMonitorWorkArea();
        ApplyBounds(WindowBoundsCalculator.CenterWithinWorkingArea(
            PreferredStartupSize,
            workArea,
            WorkAreaMargin));
    }

    public void EnsureVisibleOnCurrentMonitor()
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var workArea = GetCurrentMonitorWorkArea();
        var currentBounds = GetCurrentBounds(workArea);
        ApplyBounds(WindowBoundsCalculator.ClampToWorkingArea(
            currentBounds,
            workArea,
            0));
    }

    public void ScheduleEnsureVisibleOnCurrentMonitor()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(EnsureVisibleOnCurrentMonitor));
    }

    public void CloseApplication()
    {
        if (Application.Current is App app)
        {
            app.RequestExit();
            return;
        }

        _allowClose = true;
        Application.Current.Shutdown();
    }

    public void PrepareForApplicationExit() => _allowClose = true;

    private Rect GetCurrentMonitorWorkArea()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return SystemParameters.WorkArea;
        }

        var screen = Forms.Screen.FromHandle(handle);
        var source = HwndSource.FromHwnd(handle);
        var compositionTarget = source?.CompositionTarget;
        if (compositionTarget is null)
        {
            return SystemParameters.WorkArea;
        }

        var fromDevice = compositionTarget.TransformFromDevice;
        var topLeft = fromDevice.Transform(new Point(
            screen.WorkingArea.Left,
            screen.WorkingArea.Top));
        var bottomRight = fromDevice.Transform(new Point(
            screen.WorkingArea.Right,
            screen.WorkingArea.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    private Rect GetCurrentBounds(Rect workArea)
    {
        var restoreBounds = RestoreBounds;
        if (IsUsableBounds(restoreBounds))
        {
            return restoreBounds;
        }

        var width = double.IsFinite(Width) && Width > 0
            ? Width
            : double.IsFinite(ActualWidth) && ActualWidth > 0
                ? ActualWidth
                : Math.Min(PreferredStartupSize.Width, workArea.Width);
        var height = double.IsFinite(Height) && Height > 0
            ? Height
            : double.IsFinite(ActualHeight) && ActualHeight > 0
                ? ActualHeight
                : Math.Min(PreferredStartupSize.Height, workArea.Height);
        var left = double.IsFinite(Left) ? Left : workArea.Left;
        var top = double.IsFinite(Top) ? Top : workArea.Top;
        return new Rect(left, top, width, height);
    }

    private static bool IsUsableBounds(Rect bounds) =>
        !bounds.IsEmpty &&
        double.IsFinite(bounds.Left) &&
        double.IsFinite(bounds.Top) &&
        double.IsFinite(bounds.Width) &&
        double.IsFinite(bounds.Height) &&
        bounds.Width > 0 &&
        bounds.Height > 0;

    private void ApplyBounds(Rect bounds)
    {
        MinWidth = Math.Min(PreferredMinWidth, bounds.Width);
        MinHeight = Math.Min(PreferredMinHeight, bounds.Height);
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        ScheduleEnsureVisibleOnCurrentMonitor();

    private void OnMinimizeClicked(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnToggleMaximizeClicked(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

    private void UpdateCaptionState()
    {
        if (MaximizeGlyph is null || RestoreGlyph is null)
        {
            return;
        }

        var maximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreGlyph.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        base.OnClosed(e);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        var minimizeToTray = DataContext is MainViewModel { MinimizeToTray: true };
        var lifecycleAction = MainWindowLifecyclePolicy.Evaluate(
            MainWindowLifecycleTrigger.Closing,
            WindowState,
            minimizeToTray);

        if (lifecycleAction == MainWindowLifecycleAction.Hide)
        {
            e.Cancel = true;
            _ = WindowMotion.HideAsync(this);
        }
    }
}
