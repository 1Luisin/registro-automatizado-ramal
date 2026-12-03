using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;

namespace SCMJF.Telefonia.App.Views;

public partial class PostCallFormWindow : Window
{
    private static readonly Regex NumericDotsPattern = new("^[0-9.]*$", RegexOptions.CultureInvariant);

    public PostCallFormWindow()
    {
        InitializeComponent();
    }

    private void OnIpOrCodePreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !NumericDotsPattern.IsMatch(e.Text);
    }

    private void OnIpOrCodePasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText) ||
            e.DataObject.GetData(DataFormats.UnicodeText) is not string text ||
            !NumericDotsPattern.IsMatch(text))
        {
            e.CancelCommand();
        }
    }
}
