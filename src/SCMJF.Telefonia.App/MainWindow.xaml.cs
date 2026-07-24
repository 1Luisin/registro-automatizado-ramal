using System.ComponentModel;
using System.Windows;
using SCMJF.Telefonia.App.ViewModels;

namespace SCMJF.Telefonia.App;

public partial class MainWindow : Window
{
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    public void CloseApplication()
    {
        _allowClose = true;
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        if (DataContext is MainViewModel { MinimizeToTray: true })
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _allowClose = true;
        Application.Current.Shutdown();
    }
}
