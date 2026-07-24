namespace SCMJF.Telefonia.Infrastructure.Maintenance;

public interface IDiagnosticPackageService
{
    Task<string> CreateAsync(CancellationToken cancellationToken = default);
}
