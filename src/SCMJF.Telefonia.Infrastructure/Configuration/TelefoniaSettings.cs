namespace SCMJF.Telefonia.Infrastructure.Configuration;

public sealed class TelefoniaSettings
{
    private static readonly HashSet<string> SupportedPopupSoundExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".wma", ".m4a", ".aac" };

    public string ListenAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 8088;
    public string ReceiverAddress { get; set; } = "172.18.2.6";
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool PopupSoundEnabled { get; set; } = true;
    public string PopupSoundPath { get; set; } = string.Empty;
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
    public bool OracleCatalogEnabled { get; set; }
    public string OracleDataSource { get; set; } = "bd01:1521/prd";
    public string OracleUserId { get; set; } = "DBAMV";
    public bool OraclePasswordConfigured { get; set; }
    public bool OracleServiceOrderWriteEnabled { get; set; }
    public int OracleDefaultOfficeId { get; set; } = 29;

    public Uri GetPublicBaseUri()
        => new($"http://{ReceiverAddress}:{Port}/api/telefonia/evento", UriKind.Absolute);

    public static bool IsSupportedPopupSound(string path)
        => !string.IsNullOrWhiteSpace(path) &&
           SupportedPopupSoundExtensions.Contains(Path.GetExtension(path));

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

        var popupSoundPath = PopupSoundPath?.Trim() ?? string.Empty;
        if (popupSoundPath.Length > 1024 ||
            (!string.IsNullOrWhiteSpace(popupSoundPath) &&
             (!Path.IsPathFullyQualified(popupSoundPath) || !IsSupportedPopupSound(popupSoundPath))))
        {
            throw new InvalidOperationException(
                "O toque personalizado deve ser um arquivo MP3, WAV, WMA, M4A ou AAC em um caminho local válido.");
        }

        if (LogRetentionDays is < 1 or > 3650 || BackupRetentionDays is < 1 or > 3650)
        {
            throw new InvalidOperationException("As retenções devem ficar entre 1 e 3650 dias.");
        }

        if (Theme is not ("System" or "Claro" or "Escuro") || DurationFormat is not ("hh:mm:ss" or "compacto"))
        {
            throw new InvalidOperationException("Tema ou formato de duração inválido.");
        }

        if (OracleCatalogEnabled &&
            (string.IsNullOrWhiteSpace(OracleDataSource) || string.IsNullOrWhiteSpace(OracleUserId)))
        {
            throw new InvalidOperationException("Informe o servidor e o usuário do catálogo Oracle.");
        }

        if (OracleDataSource.Length > 256 || OracleUserId.Length > 128)
        {
            throw new InvalidOperationException("Servidor ou usuário do catálogo Oracle excede o tamanho permitido.");
        }

        if (OracleServiceOrderWriteEnabled && !OracleCatalogEnabled)
        {
            throw new InvalidOperationException("Ative os catálogos Oracle antes da gravação direta de OS.");
        }

        if (OracleServiceOrderWriteEnabled && OracleDefaultOfficeId is < 1 or > 999999)
        {
            throw new InvalidOperationException("A oficina padrão Oracle deve ficar entre 1 e 999999.");
        }
    }
}
