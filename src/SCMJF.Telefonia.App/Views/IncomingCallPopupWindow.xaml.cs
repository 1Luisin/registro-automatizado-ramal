using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Views;

public partial class IncomingCallPopupWindow : Window
{
    private const double WorkAreaMargin = 18;
    private IncomingCallPopupViewModel? _viewModel;
    private bool _isLoaded;
    private bool _userMoved;

    public IncomingCallPopupWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        PositionAtBottomRight();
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
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        DataContextChanged -= OnDataContextChanged;
        Closed -= OnClosed;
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
