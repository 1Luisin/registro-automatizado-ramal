using System.ComponentModel;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.App.Services;

public sealed class TrayIconService(
    MainWindow mainWindow,
    ITelefoniaFacade facade,
    ISettingsStore settings,
    ITelephonyListenerControl listener) : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private readonly Forms.ToolStripMenuItem _listenerStatus = new();
    private readonly Forms.ToolStripMenuItem _recentCalls = new("Últimas chamadas");
    private readonly Forms.ToolStripMenuItem _pauseNotifications = new();
    private Forms.ContextMenuStrip? _menu;
    private Drawing.Icon? _applicationIcon;
    private bool _initialized;
    private int _disposed;

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        var menu = _menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir SCMJF Telefonia", null, (_, _) => ShowMainWindow());
        _listenerStatus.Enabled = false;
        menu.Items.Add(_listenerStatus);
        menu.Items.Add(_recentCalls);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_pauseNotifications);
        _pauseNotifications.Click += async (_, _) => await ToggleNotificationsAsync();
        menu.Items.Add("Iniciar receptor", null, async (_, _) => await StartListenerAsync());
        menu.Items.Add("Parar receptor", null, async (_, _) => await StopListenerAsync());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitApplication());
        menu.Opening += OnMenuOpening;

        _applicationIcon = LoadApplicationIcon();
        _icon.Icon = _applicationIcon;
        _icon.Text = "SCMJF Telefonia";
        _icon.Visible = true;
        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => ShowMainWindow();
        UpdateStatusItems();
    }

    public void ShowBalloon(string title, string message, Forms.ToolTipIcon icon = Forms.ToolTipIcon.Info)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = message;
        _icon.BalloonTipIcon = icon;
        _icon.ShowBalloonTip(4000);
    }

    private async void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        UpdateStatusItems();
        try
        {
            var dashboard = await facade.GetDashboardAsync();
            _recentCalls.DropDownItems.Clear();
            foreach (var call in dashboard.RecentCalls.Take(5))
            {
                var item = new Forms.ToolStripMenuItem($"{call.LocalDateTime:HH:mm}  {call.Name} · {call.Status}") { Enabled = false };
                _recentCalls.DropDownItems.Add(item);
            }
            if (_recentCalls.DropDownItems.Count == 0)
            {
                _recentCalls.DropDownItems.Add(new Forms.ToolStripMenuItem("Nenhuma chamada registrada") { Enabled = false });
            }
        }
        catch
        {
            _recentCalls.DropDownItems.Clear();
            _recentCalls.DropDownItems.Add(new Forms.ToolStripMenuItem("Histórico indisponível") { Enabled = false });
        }
    }

    private async Task ToggleNotificationsAsync()
    {
        var value = settings.Current;
        value.NotificationsPaused = !value.NotificationsPaused;
        await settings.SaveAsync(value);
        UpdateStatusItems();
    }

    private async Task StartListenerAsync()
    {
        try
        {
            await listener.StartListenerAsync();
            ShowBalloon("Receptor iniciado", $"Escutando na porta {settings.Current.Port}.");
        }
        catch (Exception exception)
        {
            ShowBalloon("Não foi possível iniciar", exception.Message, Forms.ToolTipIcon.Error);
        }
        UpdateStatusItems();
    }

    private async Task StopListenerAsync()
    {
        await listener.StopListenerAsync();
        ShowBalloon("Receptor parado", "Novos eventos não serão recebidos até o receptor ser iniciado.", Forms.ToolTipIcon.Warning);
        UpdateStatusItems();
    }

    private void UpdateStatusItems()
    {
        _listenerStatus.Text = listener.IsRunning
            ? $"Receptor ativo · porta {settings.Current.Port}"
            : "Receptor parado";
        _pauseNotifications.Text = settings.Current.NotificationsPaused
            ? "Retomar notificações"
            : "Pausar notificações";
    }

    private void ShowMainWindow()
    {
        mainWindow.Show();
        if (mainWindow.WindowState == System.Windows.WindowState.Minimized)
        {
            mainWindow.WindowState = System.Windows.WindowState.Normal;
        }
        mainWindow.ScheduleEnsureVisibleOnCurrentMonitor();
        mainWindow.Activate();
    }

    private void ExitApplication()
    {
        mainWindow.CloseApplication();
    }

    private static Drawing.Icon LoadApplicationIcon()
    {
        try
        {
            var resourceUri = new Uri(
                "pack://application:,,,/SCMJF.Telefonia;component/Assets/SCMJF.Telefonia.ico",
                UriKind.Absolute);
            var resource = System.Windows.Application.GetResourceStream(resourceUri);
            if (resource is not null)
            {
                using (resource.Stream)
                using (var icon = new Drawing.Icon(resource.Stream))
                {
                    return (Drawing.Icon)icon.Clone();
                }
            }
        }
        catch (Exception)
        {
            // A extração do executável abaixo mantém a bandeja funcional se o recurso falhar.
        }

        try
        {
            var executablePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                using var icon = Drawing.Icon.ExtractAssociatedIcon(executablePath);
                if (icon is not null)
                {
                    return (Drawing.Icon)icon.Clone();
                }
            }
        }
        catch (Exception)
        {
            // O ícone do sistema é o último fallback e não pertence a este serviço.
        }

        return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _icon.Visible = false;
        _icon.ContextMenuStrip = null;
        _icon.Dispose();
        _menu?.Dispose();
        _menu = null;
        _applicationIcon?.Dispose();
        _applicationIcon = null;
    }
}
