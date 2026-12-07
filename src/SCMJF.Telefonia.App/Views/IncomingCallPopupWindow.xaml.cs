using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Views;

public partial class IncomingCallPopupWindow : Window
{
    private const double WorkAreaMargin = 18;
    private static readonly TimeSpan VisibilityRefreshInterval = TimeSpan.FromMilliseconds(400);
    private readonly DispatcherTimer _visibilityTimer;
    private IncomingCallPopupViewModel? _viewModel;
    private IVirtualDesktopManager? _virtualDesktopManager;
    private IntPtr _windowHandle;
    private bool _isLoaded;
    private bool _userMoved;

    public IncomingCallPopupWindow()
    {
        InitializeComponent();
        _visibilityTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = VisibilityRefreshInterval
        };
        _visibilityTimer.Tick += OnVisibilityTimerTick;
        SourceInitialized += OnSourceInitialized;
        Activated += OnActivated;
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _windowHandle = new WindowInteropHelper(this).Handle;
        try
        {
            _virtualDesktopManager = (IVirtualDesktopManager)new VirtualDesktopManagerCom();
        }
        catch (COMException)
        {
            _virtualDesktopManager = null;
        }
        catch (InvalidCastException)
        {
            _virtualDesktopManager = null;
        }

        KeepAboveOtherWindows();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        PositionAtBottomRight();
        KeepAboveOtherWindows();
        _visibilityTimer.Start();
    }

    private void OnActivated(object? sender, EventArgs e) => KeepAboveOtherWindows();

    private void OnVisibilityTimerTick(object? sender, EventArgs e)
    {
        FollowCurrentVirtualDesktop();
        KeepAboveOtherWindows();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isLoaded && !_userMoved)
        {
            _ = Dispatcher.BeginInvoke(PositionAtBottomRight, DispatcherPriority.Loaded);
        }
    }

    private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            e.OriginalSource is not DependencyObject source ||
            FindAncestor<Button>(source) is not null)
        {
            return;
        }

        _userMoved = true;
        DragMove();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = e.NewValue as IncomingCallPopupViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            ApplyViewModelLayout();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IncomingCallPopupViewModel.IsCompact))
        {
            return;
        }

        ApplyViewModelLayout();
        _userMoved = false;
        _ = Dispatcher.BeginInvoke(() =>
        {
            UpdateLayout();
            PositionAtBottomRight();
        }, DispatcherPriority.Loaded);
    }

    private void ApplyViewModelLayout()
    {
        if (_viewModel is null)
        {
            return;
        }

        Width = _viewModel.PopupWidth;
        MaxHeight = _viewModel.IsCompact ? 360d : 640d;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _visibilityTimer.Stop();
        _visibilityTimer.Tick -= OnVisibilityTimerTick;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        SourceInitialized -= OnSourceInitialized;
        Activated -= OnActivated;
        DataContextChanged -= OnDataContextChanged;
        Closed -= OnClosed;
        ReleaseVirtualDesktopManager();
    }

    private void FollowCurrentVirtualDesktop()
    {
        if (_windowHandle == IntPtr.Zero || _virtualDesktopManager is null)
        {
            return;
        }

        try
        {
            var currentResult = _virtualDesktopManager.IsWindowOnCurrentVirtualDesktop(
                _windowHandle,
                out var isOnCurrentDesktop);
            if (currentResult < 0 || isOnCurrentDesktop)
            {
                return;
            }

            var foregroundWindow = PopupWindowNativeMethods.GetForegroundWindow();
            if (foregroundWindow == IntPtr.Zero || foregroundWindow == _windowHandle)
            {
                return;
            }

            var desktopResult = _virtualDesktopManager.GetWindowDesktopId(
                foregroundWindow,
                out var currentDesktopId);
            if (desktopResult < 0 || currentDesktopId == Guid.Empty)
            {
                return;
            }

            var moveResult = _virtualDesktopManager.MoveWindowToDesktop(_windowHandle, ref currentDesktopId);
            if (moveResult >= 0)
            {
                KeepAboveOtherWindows();
            }
        }
        catch (COMException)
        {
            ReleaseVirtualDesktopManager();
        }
        catch (InvalidComObjectException)
        {
            ReleaseVirtualDesktopManager();
        }
    }

    private void ReleaseVirtualDesktopManager()
    {
        if (_virtualDesktopManager is not null && Marshal.IsComObject(_virtualDesktopManager))
        {
            try
            {
                _ = Marshal.FinalReleaseComObject(_virtualDesktopManager);
            }
            catch (InvalidComObjectException)
            {
            }
        }
        _virtualDesktopManager = null;
    }

    private void KeepAboveOtherWindows()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return;
        }

        _ = PopupWindowNativeMethods.SetWindowPos(
            _windowHandle,
            PopupWindowNativeMethods.TopmostWindow,
            0,
            0,
            0,
            0,
            PopupWindowNativeMethods.NoMove |
            PopupWindowNativeMethods.NoSize |
            PopupWindowNativeMethods.NoActivate |
            PopupWindowNativeMethods.NoOwnerZOrder);
    }

    private void PositionAtBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        Left = Math.Max(workArea.Left, workArea.Right - ActualWidth - WorkAreaMargin);
        Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight - WorkAreaMargin);
    }

    private static T? FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        for (var current = source; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is T ancestor)
            {
                return ancestor;
            }
        }

        return null;
    }
}

[ComImport]
[Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IVirtualDesktopManager
{
    [PreserveSig]
    int IsWindowOnCurrentVirtualDesktop(
        IntPtr topLevelWindow,
        [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);

    [PreserveSig]
    int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

    [PreserveSig]
    int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
}

[ComImport]
[Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")]
internal class VirtualDesktopManagerCom;

internal static class PopupWindowNativeMethods
{
    internal static readonly IntPtr TopmostWindow = new(-1);
    internal const uint NoSize = 0x0001;
    internal const uint NoMove = 0x0002;
    internal const uint NoActivate = 0x0010;
    internal const uint NoOwnerZOrder = 0x0200;

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        IntPtr windowHandle,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
