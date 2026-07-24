namespace SCMJF.Telefonia.Core.Utilities;

public static class DurationFormatter
{
    public static string Format(TimeSpan duration)
    {
        var ticks = Math.Max(0, duration.Ticks);
        var totalSeconds = ticks / TimeSpan.TicksPerSecond;
        return FormatSeconds(totalSeconds);
    }

    public static string FormatSeconds(long totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds % 3600 / 60;
        var seconds = totalSeconds % 60;
        return $"{hours:00}:{minutes:00}:{seconds:00}";
    }
}
