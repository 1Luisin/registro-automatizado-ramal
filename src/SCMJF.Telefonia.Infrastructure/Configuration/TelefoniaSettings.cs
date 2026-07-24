namespace SCMJF.Telefonia.Infrastructure.Configuration;

public sealed class TelefoniaSettings
{
    public string ListenAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 8088;
    public string ReceiverAddress { get; set; } = "172.18.2.6";
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool PopupSoundEnabled { get; set; } = true;
    public int PopupDurationSeconds { get; set; }
    public string Theme { get; set; } = "System";
    public bool RequireToken { get; set; }
    public bool ReceiverTokenConfigured { get; set; }
    public int CorrelationWindowHours { get; set; } = 12;
    public int LogRetentionDays { get; set; } = 31;
    public bool AutomaticDailyBackup { get; set; } = true;
    public int BackupRetentionDays { get; set; } = 30;
    public bool NotificationsPaused { get; set; }
    public string DurationFormat { get; set; } = "hh:mm:ss";

    public Uri GetPublicBaseUri()
        => new($"http://{ReceiverAddress}:{Port}/api/telefonia/evento", UriKind.Absolute);

    public void Validate()
    {
        if (Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("A porta deve estar entre 1 e 65535.");
        }

        if (CorrelationWindowHours is < 1 or > 168)
        {
            throw new InvalidOperationException("A janela de correlação deve estar entre 1 e 168 horas.");
        }

        if (!System.Net.IPAddress.TryParse(ListenAddress, out _))
        {
            throw new InvalidOperationException("O IP de escuta não é válido.");
        }

        if (!System.Net.IPAddress.TryParse(ReceiverAddress, out _))
        {
            throw new InvalidOperationException("O endereço anunciado do receptor não é um IP válido.");
        }


        if (PopupDurationSeconds is < 0 or > 3600)
        {
            throw new InvalidOperationException("A duração do pop-up deve ficar entre 0 e 3600 segundos.");
        }

        if (LogRetentionDays is < 1 or > 3650 || BackupRetentionDays is < 1 or > 3650)
        {
            throw new InvalidOperationException("As retenções devem ficar entre 1 e 3650 dias.");
        }

        if (Theme is not ("System" or "Claro" or "Escuro") || DurationFormat is not ("hh:mm:ss" or "compacto"))
        {
            throw new InvalidOperationException("Tema ou formato de duração inválido.");
        }
    }
}
