using System.Windows;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Views;

public partial class CallDetailsWindow : Window
{
    private static readonly Size PreferredSize = new(1080, 780);
    private static readonly Size PreferredMinimumSize = new(820, 560);

    public CallDetailsWindow(CallDetailsModel details)
    {
        ArgumentNullException.ThrowIfNull(details);
        InitializeComponent();
        DataContext = details;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DialogWindowPlacement.FitAndCenterOnOwner(
            this,
            PreferredSize,
            PreferredMinimumSize);
    }
}
