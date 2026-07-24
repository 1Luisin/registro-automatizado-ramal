namespace SCMJF.Telefonia.Core.Models;

public sealed record CallDurations(
    TimeSpan Ring,
    TimeSpan Connected,
    TimeSpan Hold,
    TimeSpan Talk,
    TimeSpan Total)
{
    public static CallDurations Zero { get; } = new(
        TimeSpan.Zero,
        TimeSpan.Zero,
        TimeSpan.Zero,
        TimeSpan.Zero,
        TimeSpan.Zero);
}
