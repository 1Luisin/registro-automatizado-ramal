using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace SCMJF.Telefonia.Listener;

public static class TelephonyListenerEndpointRouteBuilderExtensions
{
    public static IEndpointRouteBuilder MapTelephonyListenerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/", ReceiveEventAsync)
            .WithName("LegacyTelephonyEvent");
        endpoints.MapGet("/api/telefonia/evento", ReceiveEventAsync)
            .WithName("TelephonyEvent");
        endpoints.MapGet("/health", HealthAsync)
            .WithName("TelephonyListenerHealth");

        return endpoints;
    }

    private static async Task<IResult> ReceiveEventAsync(
        HttpContext context,
        TelephonyEventIngress ingress,
        CancellationToken cancellationToken)
    {
        var result = await ingress.ReceiveAsync(context, cancellationToken);

        return result.Status switch
        {
            TelephonyIngressStatus.Accepted => Results.Ok(new
            {
                accepted = true,
                rawEventId = result.IncomingEventId,
                eventType = result.EventName
            }),
            TelephonyIngressStatus.Invalid => Results.BadRequest(new
            {
                accepted = false,
                error = result.Error
            }),
            TelephonyIngressStatus.Forbidden => Results.StatusCode(StatusCodes.Status403Forbidden),
            TelephonyIngressStatus.Unauthorized => Results.Unauthorized(),
            _ => Results.Json(
                new { accepted = false, error = "O evento não pôde ser registrado." },
                statusCode: StatusCodes.Status503ServiceUnavailable)
        };
    }

    private static IResult HealthAsync(
        IOptionsMonitor<TelephonyListenerOptions> options,
        TimeProvider timeProvider)
    {
        var version = typeof(TelephonyListenerEndpointRouteBuilderExtensions)
            .Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            ?? typeof(TelephonyListenerEndpointRouteBuilderExtensions).Assembly.GetName().Version?.ToString()
            ?? "unknown";

        return Results.Ok(new
        {
            status = "ok",
            listener = true,
            port = options.CurrentValue.Port,
            version,
            timestampUtc = timeProvider.GetUtcNow()
        });
    }
}
