using SCMJF.Telefonia.Core.Models;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ITelephonyDataChangeSource
{
    event EventHandler<TelephonyDataChangedEventArgs>? DataChanged;
}
