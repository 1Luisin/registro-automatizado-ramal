namespace SCMJF.Telefonia.Infrastructure.Windows;

public interface IWindowsStartupService
{
    bool IsEnabled();
    void SetEnabled(bool enabled, string executablePath);
}
