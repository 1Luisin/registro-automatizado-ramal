using System.Windows;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Views;

public partial class CallDetailsWindow : Window
{
    public CallDetailsWindow(CallDetailsModel details)
    {
        ArgumentNullException.ThrowIfNull(details);
        InitializeComponent();
        DataContext = details;
    }
}
