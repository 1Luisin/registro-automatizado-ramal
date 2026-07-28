using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Models;

public sealed class TelephonyDataChangedEventArgs(TelephonyDataArea areas) : EventArgs
{
    public TelephonyDataArea Areas { get; } = areas;
}
