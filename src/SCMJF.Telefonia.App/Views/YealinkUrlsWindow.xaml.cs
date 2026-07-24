using System.Windows;

namespace SCMJF.Telefonia.App.Views;

public partial class YealinkUrlsWindow : Window
{
    public YealinkUrlsWindow(string deviceName, IReadOnlyDictionary<string, string> urls)
    {
        ArgumentNullException.ThrowIfNull(urls);
        Urls = urls.ToArray();
        InitializeComponent();
        DeviceNameTextBlock.Text = string.IsNullOrWhiteSpace(deviceName)
            ? "Telefone Yealink"
            : deviceName;
    }

    public IReadOnlyList<KeyValuePair<string, string>> Urls { get; }

    private void OnCopyOneClicked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { DataContext: KeyValuePair<string, string> item })
        {
            CopyToClipboard(item.Value, $"URL de {item.Key} copiada.");
        }
    }

    private void OnCopyAllClicked(object sender, RoutedEventArgs e)
    {
        var content = string.Join(Environment.NewLine + Environment.NewLine,
            Urls.Select(item => $"{item.Key}:{Environment.NewLine}{item.Value}"));
        CopyToClipboard(content, $"{Urls.Count} URLs copiadas.");
    }

    private void CopyToClipboard(string content, string successMessage)
    {
        try
        {
            Clipboard.SetText(content);
            StatusTextBlock.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");
            StatusTextBlock.Text = successMessage;
        }
        catch (Exception)
        {
            StatusTextBlock.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            StatusTextBlock.Text = "Não foi possível acessar a área de transferência. Tente novamente.";
        }
    }
}
