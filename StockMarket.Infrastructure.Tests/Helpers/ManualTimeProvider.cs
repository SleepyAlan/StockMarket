namespace StockMarket.Infrastructure.Tests.Helpers;

/// <summary>
/// A clock that moves only when a test calls <see cref="Advance"/>. Timestamps follow the same clock, so
/// elapsed-time measurements work too. Timers aren't simulated.
/// </summary>
public sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public ManualTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public override long GetTimestamp() => _utcNow.UtcTicks;

    public void Advance(TimeSpan by) => _utcNow += by;
}
