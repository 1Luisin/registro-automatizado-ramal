using System.Windows;

namespace SCMJF.Telefonia.App.Views;

public partial class IncomingCallPopupWindow : Window
{
    private const double WorkAreaMargin = 18;

    public IncomingCallPopupWindow()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => PositionAtBottomRight();

    private void PositionAtBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        Left = Math.Max(workArea.Left, workArea.Right - ActualWidth - WorkAreaMargin);
        Top = Math.Max(workArea.Top, workArea.Bottom - ActualHeight - WorkAreaMargin);
    }
}
