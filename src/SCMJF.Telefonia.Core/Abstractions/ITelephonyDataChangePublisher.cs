using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Abstractions;

public interface ITelephonyDataChangePublisher
{
    void Publish(TelephonyDataArea areas);
}
