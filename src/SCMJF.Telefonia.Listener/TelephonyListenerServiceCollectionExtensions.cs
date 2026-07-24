using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SCMJF.Telefonia.Listener;

public static class TelephonyListenerServiceCollectionExtensions
{
    /// <summary>
    /// Registers event reception and background processing. The application must also register
    /// IIncomingEventStore and IIncomingEventProcessor implementations.
    /// </summary>
    public static IServiceCollection AddTelephonyListener(
        this IServiceCollection services,
        Action<TelephonyListenerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var optionsBuilder = services
            .AddOptions<TelephonyListenerOptions>()
            .Validate(TelephonyListenerOptions.HasValidBindAddress, "Listener:BindAddress deve ser um endereço IP válido.")
            .Validate(TelephonyListenerOptions.HasValidPort, "Listener:Port deve estar entre 1 e 65535.")
            .Validate(TelephonyListenerOptions.HasUsableToken, "Listener:Token é obrigatório quando RequireToken está habilitado.")
            .Validate(TelephonyListenerOptions.HasValidSourceRules, "Listener:AllowedSourceIps contém um endereço ou CIDR inválido.")
            .ValidateOnStart();

        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        services.AddRouting();
        services.AddLogging(logging =>
        {
            // ASP.NET Core's request-start diagnostic includes the complete URL. Suppressing it
            // prevents a query-string token from reaching any configured logging provider.
            logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        });
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IIncomingEventChannel, TelephonyEventQueue>();
        services.TryAddSingleton<TelephonyEventIngress>();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IHostedService, TelephonyEventProcessingWorker>());

        return services;
    }

    /// <summary>
    /// Starts a dedicated Kestrel server as part of an existing Generic Host (for example WPF).
    /// </summary>
    public static IServiceCollection AddEmbeddedTelephonyListener(
        this IServiceCollection services,
        Action<TelephonyListenerOptions>? configure = null)
    {
        services.AddTelephonyListener(configure);
        services.TryAddSingleton<EmbeddedTelephonyListenerHostedService>();
        services.TryAddSingleton<ITelephonyListenerControl>(provider =>
            provider.GetRequiredService<EmbeddedTelephonyListenerHostedService>());
        services.AddSingleton<IHostedService>(provider =>
            provider.GetRequiredService<EmbeddedTelephonyListenerHostedService>());
        return services;
    }
}
