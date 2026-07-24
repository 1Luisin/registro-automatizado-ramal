using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Infrastructure.Events;

public sealed class CallNotificationHub(ILogger<CallNotificationHub> logger) : ICallNotificationPublisher
{
    public event EventHandler<CallNotification>? NotificationPublished;

    public ValueTask PublishAsync(CallNotification notification, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (EventHandler<CallNotification> handler in NotificationPublished?.GetInvocationList() ?? [])
        {
            try
            {
                handler(this, notification);
            }
            catch (Exception exception)
            {
                logger.LogWarning("Assinante de notificação falhou: {ExceptionType}", exception.GetType().Name);
            }
        }

        return ValueTask.CompletedTask;
    }
}
