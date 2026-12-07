using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Infrastructure.Configuration;
using SCMJF.Telefonia.Infrastructure.Data;
using SCMJF.Telefonia.Infrastructure.Events;
using SCMJF.Telefonia.Infrastructure.Maintenance;
using SCMJF.Telefonia.Infrastructure.Oracle;
using SCMJF.Telefonia.Infrastructure.Security;
using SCMJF.Telefonia.Infrastructure.Windows;
using SCMJF.Telefonia.Infrastructure.Yealink;
using SCMJF.Telefonia.Listener;

namespace SCMJF.Telefonia.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddTelefoniaInfrastructure(this IServiceCollection services, ApplicationPaths paths)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(paths);
        paths.EnsureCreated();

        services.AddSingleton(paths);
        services.AddSingleton<ISettingsStore, JsonSettingsStore>();
        services.AddSingleton<ISecretStore, DpapiSecretStore>();
        services.AddSingleton<IYealinkCredentialStore, YealinkCredentialStore>();
        services.AddSingleton<IWindowsStartupService, WindowsStartupService>();
        services.AddSingleton<IDatabaseMaintenanceService, SqliteMaintenanceService>();
        services.AddSingleton<IDiagnosticPackageService, DiagnosticPackageService>();
        services.AddSingleton<IOracleCatalogReader, OracleCatalogReader>();
        services.AddSingleton<IOracleServiceOrderWriter, OracleServiceOrderWriter>();
        services.AddSingleton<OracleServiceOrderSynchronizer>();
        services.AddSingleton<IOracleServiceOrderSynchronizer>(provider =>
            provider.GetRequiredService<OracleServiceOrderSynchronizer>());
        services.AddHostedService(provider => provider.GetRequiredService<OracleServiceOrderSynchronizer>());

        var connectionString = $"Data Source={paths.DatabasePath};Cache=Shared;Foreign Keys=True;Pooling=True;Default Timeout=5";
        services.AddPooledDbContextFactory<TelefoniaDbContext>(options =>
            options.UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly(typeof(TelefoniaDbContext).Assembly.FullName)));

        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<TelephonyDataChangeHub>();
        services.AddSingleton<ITelephonyDataChangePublisher>(provider => provider.GetRequiredService<TelephonyDataChangeHub>());
        services.AddSingleton<ITelephonyDataChangeSource>(provider => provider.GetRequiredService<TelephonyDataChangeHub>());
        services.AddSingleton<IDeviceRepository, DeviceRepository>();
        services.AddSingleton<IRawEventRepository, RawEventRepository>();
        services.AddSingleton<ICallRepository, CallRepository>();
        services.AddSingleton<IContactRepository, ContactRepository>();
        services.AddSingleton<ICommandAuditRepository, CommandAuditRepository>();
        services.AddSingleton<CallNotificationHub>();
        services.AddSingleton<ICallNotificationPublisher>(provider => provider.GetRequiredService<CallNotificationHub>());
        services.AddSingleton<ITelephonyEventProcessor, PersistentTelephonyEventProcessor>();
        services.AddSingleton<ListenerPersistenceAdapter>();
        services.AddSingleton<IIncomingEventStore>(provider => provider.GetRequiredService<ListenerPersistenceAdapter>());
        services.AddSingleton<IIncomingEventRecoverySource>(provider => provider.GetRequiredService<ListenerPersistenceAdapter>());
        services.AddSingleton<IIncomingEventProcessor, ListenerEventProcessorAdapter>();
        services.AddSingleton<IYealinkCommandService, YealinkCommandService>();
        services.AddHostedService<AutomaticBackupService>();
        return services;
    }
}
