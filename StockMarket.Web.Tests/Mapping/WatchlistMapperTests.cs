using FluentAssertions;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Watchlists;

namespace StockMarket.Web.Tests.Mapping;

public sealed class WatchlistMapperTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 5, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ToIndexViewModel_MapsEachWatchlistInTheOrderGiven()
    {
        // Arrange: deliberately not A-Z; the query sorts, and the mapper keeps its order
        var summaries = new[]
        {
            new WatchlistSummary(Guid.NewGuid(), "Tech", 3, Created),
            new WatchlistSummary(Guid.NewGuid(), "Dividends", 0, Created)
        };

        // Act
        var model = WatchlistMapper.ToIndexViewModel(summaries, new CreateWatchlistInput());

        // Assert
        model.Watchlists.Select(row => (row.Id, row.Name, row.StockCount)).Should().Equal(
            (summaries[0].Id, "Tech", 3),
            (summaries[1].Id, "Dividends", 0));
    }

    [Fact]
    public void ToIndexViewModel_WithNoWatchlists_HasAnEmptyList()
    {
        // Act
        var model = WatchlistMapper.ToIndexViewModel(Array.Empty<WatchlistSummary>(), new CreateWatchlistInput());

        // Assert
        model.Watchlists.Should().BeEmpty();
    }

    [Fact]
    public void ToIndexViewModel_PassesTheFormInputThrough()
    {
        // Arrange: after a failed post this is the input as posted, so the form shows it again
        var input = new CreateWatchlistInput { Name = "Tech" };

        // Act
        var model = WatchlistMapper.ToIndexViewModel(Array.Empty<WatchlistSummary>(), input);

        // Assert
        model.NewWatchlist.Should().BeSameAs(input);
    }

    [Theory]
    [InlineData(0, "No stocks")]
    [InlineData(1, "1 stock")]
    [InlineData(2, "2 stocks")]
    [InlineData(12, "12 stocks")]
    public void ToIndexViewModel_DescribesEachStockCount(int count, string expected)
    {
        // Arrange
        var summaries = new[] { new WatchlistSummary(Guid.NewGuid(), "Tech", count, Created) };

        // Act
        var model = WatchlistMapper.ToIndexViewModel(summaries, new CreateWatchlistInput());

        // Assert
        model.Watchlists.Single().StockCountText.Should().Be(expected);
    }

    [Fact]
    public void ToIndexViewModel_WhenWatchlistsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => WatchlistMapper.ToIndexViewModel(null!, new CreateWatchlistInput());

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("watchlists");
    }

    [Fact]
    public void ToIndexViewModel_WhenNewWatchlistIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => WatchlistMapper.ToIndexViewModel(Array.Empty<WatchlistSummary>(), null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("newWatchlist");
    }
}
