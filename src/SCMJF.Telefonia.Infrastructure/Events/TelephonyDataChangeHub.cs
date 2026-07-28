using Microsoft.Extensions.Logging;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Infrastructure.Events;

public sealed class TelephonyDataChangeHub(ILogger<TelephonyDataChangeHub> logger)
    : ITelephonyDataChangePublisher, ITelephonyDataChangeSource
{
    public event EventHandler<TelephonyDataChangedEventArgs>? DataChanged;

    public void Publish(TelephonyDataArea areas)
    {
        if (areas == TelephonyDataArea.None)
        {
            return;
        }

        if ((areas & ~TelephonyDataArea.All) != TelephonyDataArea.None)
        {
            throw new ArgumentOutOfRangeException(nameof(areas), areas, "A area de dados informada nao e valida.");
        }

        var eventArgs = new TelephonyDataChangedEventArgs(areas);
        foreach (EventHandler<TelephonyDataChangedEventArgs> handler in DataChanged?.GetInvocationList() ?? [])
        {
            try
            {
                handler(this, eventArgs);
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "Assinante de invalidacao de dados falhou: {ExceptionType}",
                    exception.GetType().Name);
            }
        }
    }
}
