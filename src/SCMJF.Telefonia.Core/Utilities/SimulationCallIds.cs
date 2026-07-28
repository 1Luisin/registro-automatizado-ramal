namespace SCMJF.Telefonia.Core.Utilities;

public static class SimulationCallIds
{
    public const string Prefix = "SIM-";

    public static bool IsSimulation(string? callId)
        => !string.IsNullOrWhiteSpace(callId) &&
           callId.StartsWith(Prefix, StringComparison.Ordinal);
}
