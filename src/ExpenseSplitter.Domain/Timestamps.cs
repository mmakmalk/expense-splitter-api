namespace ExpenseSplitter.Domain;

/// <summary>
/// PostgreSQL stores time to the microsecond; .NET counts in 100-nanosecond ticks.
/// Rounding down to whole microseconds BEFORE storing means the value the API returns right away
/// is exactly the value it returns after reading it back from the database.
/// </summary>
public static class Timestamps
{
    public static DateTimeOffset ToStoragePrecision(this DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
