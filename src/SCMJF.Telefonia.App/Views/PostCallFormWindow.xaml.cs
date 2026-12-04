using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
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

    private void OnCatalogComboBoxPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is ComboBox comboBox)
        {
            comboBox.IsDropDownOpen = true;
        }
    }

    private void OnCatalogComboBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is ComboBox comboBox && e.Key is Key.Back or Key.Delete)
        {
            comboBox.IsDropDownOpen = true;
        }
    }
}
