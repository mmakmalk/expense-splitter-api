namespace ExpenseSplitter.Domain.Tests;

public class TimestampsTests
{
    [Fact]
    public void Storage_precision_drops_sub_microsecond_ticks_and_converts_to_utc()
    {
        var polish = new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.FromHours(1)).AddTicks(1234567);

        var stored = polish.ToStoragePrecision();

        Assert.Equal(TimeSpan.Zero, stored.Offset);
        Assert.Equal(0, stored.Ticks % TimeSpan.TicksPerMicrosecond);
        Assert.Equal(polish.AddTicks(-7), stored); // 1 234 567 ticks → 1 234 560
    }
}
