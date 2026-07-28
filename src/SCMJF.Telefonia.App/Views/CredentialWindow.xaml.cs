using System.Windows;
using SCMJF.Telefonia.App.Services;

namespace SCMJF.Telefonia.App.Views;

public partial class CredentialWindow : Window
{
    private static readonly Size PreferredSize = new(520, 520);
    private static readonly Size PreferredMinimumSize = new(460, 430);

    public CredentialWindow(string deviceName)
    {
        InitializeComponent();
        DeviceNameTextBlock.Text = string.IsNullOrWhiteSpace(deviceName)
            ? "Telefone Yealink"
            : deviceName;
        Loaded += (_, _) => UserNameTextBox.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DialogWindowPlacement.FitAndCenterOnOwner(
            this,
            PreferredSize,
            PreferredMinimumSize);
    }

    public string UserName { get; private set; } = string.Empty;
    public string Password { get; private set; } = string.Empty;

    public void ClearPassword()
    {
        Password = string.Empty;
        CredentialPasswordBox.Clear();
    }

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        var userName = UserNameTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(CredentialPasswordBox.Password))
        {
            ValidationTextBlock.Text = "Informe o usuário e a senha administrativa.";
            if (string.IsNullOrWhiteSpace(userName))
            {
                UserNameTextBox.Focus();
            }
            else
            {
                CredentialPasswordBox.Focus();
            }

            return;
        }

        UserName = userName;
        Password = CredentialPasswordBox.Password;
        DialogResult = true;
    }

    private void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        ClearPassword();
        DialogResult = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DialogResult != true)
        {
            ClearPassword();
        }

        base.OnClosed(e);
    }
}
