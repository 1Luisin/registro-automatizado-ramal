using System.ComponentModel;
using System.Windows;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App.Views;

public partial class SettingsView : System.Windows.Controls.UserControl
{
    private SettingsViewModel? _viewModel;

    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();
        AttachViewModel(e.NewValue as SettingsViewModel);

        TokenPasswordBox.Clear();
        OraclePasswordBox.Clear();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
        => AttachViewModel(DataContext as SettingsViewModel);

    private void OnTokenPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.NewToken = TokenPasswordBox.Password;
        }
    }

    private void OnOraclePasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.NewOraclePassword = OraclePasswordBox.Password;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.NewToken) && string.IsNullOrEmpty(_viewModel?.NewToken))
        {
            Dispatcher.InvokeAsync(TokenPasswordBox.Clear);
        }


        if (e.PropertyName == nameof(SettingsViewModel.NewOraclePassword) &&
            string.IsNullOrEmpty(_viewModel?.NewOraclePassword))
        {
            Dispatcher.InvokeAsync(OraclePasswordBox.Clear);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => DetachViewModel();

    private void AttachViewModel(SettingsViewModel? viewModel)
    {
        if (viewModel is null || ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        _viewModel = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void DetachViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }
    }
}
