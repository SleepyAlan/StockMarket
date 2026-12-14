namespace StockMarket.Application.Tests.Helpers;

/// <summary>A <see cref="TimeProvider"/> stopped at one instant, so a test decides exactly what "now" is.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
