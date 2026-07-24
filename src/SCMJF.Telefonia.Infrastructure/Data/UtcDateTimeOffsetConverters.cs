using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SCMJF.Telefonia.Infrastructure.Data;

/// <summary>
/// Persists UTC timestamps as sortable INTEGER ticks in SQLite. SQLite cannot
/// order or compare its native DateTimeOffset TEXT mapping server-side.
/// </summary>
public sealed class UtcDateTimeOffsetToTicksConverter : ValueConverter<DateTimeOffset, long>
{
    public UtcDateTimeOffsetToTicksConverter()
        : base(
            value => value.UtcTicks,
            value => new DateTimeOffset(value, TimeSpan.Zero))
    {
    }
}

public sealed class UtcNullableDateTimeOffsetToTicksConverter : ValueConverter<DateTimeOffset?, long?>
{
    public UtcNullableDateTimeOffsetToTicksConverter()
        : base(
            value => value.HasValue ? value.Value.UtcTicks : null,
            value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null)
    {
    }
}
