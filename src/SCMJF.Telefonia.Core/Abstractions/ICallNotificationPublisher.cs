using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ICallNotificationPublisher
{
    ValueTask PublishAsync(
        CallNotification notification,
        CancellationToken cancellationToken = default);
}
