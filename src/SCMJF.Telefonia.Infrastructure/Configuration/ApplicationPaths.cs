namespace SCMJF.Telefonia.Infrastructure.Configuration;

public sealed class ApplicationPaths
{
    public const string VendorDirectory = "SCMJF";
    public const string ProductDirectory = "Telefonia";

    public ApplicationPaths(string? localApplicationData = null)
    {
        var local = localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        RootDirectory = Path.Combine(local, VendorDirectory, ProductDirectory);
        DataDirectory = Path.Combine(RootDirectory, "Data");
        LogDirectory = Path.Combine(RootDirectory, "Logs");
        BackupDirectory = Path.Combine(RootDirectory, "Backups");
        DiagnosticDirectory = Path.Combine(RootDirectory, "Diagnosticos");
        DatabasePath = Path.Combine(DataDirectory, "telefonia.db");
        PendingRestorePath = Path.Combine(DataDirectory, "telefonia.restore.pending.db");
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        SecretDirectory = Path.Combine(DataDirectory, "Secrets");
    }

    public string RootDirectory { get; }
    public string DataDirectory { get; }
    public string LogDirectory { get; }
    public string BackupDirectory { get; }
    public string DiagnosticDirectory { get; }
    public string DatabasePath { get; }
    public string PendingRestorePath { get; }
    public string SettingsPath { get; }
    public string SecretDirectory { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(DiagnosticDirectory);
        Directory.CreateDirectory(SecretDirectory);
    }
}
