using FluentAssertions;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Domain.ValueObjects;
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

    [Fact]
    public void ToDetailsViewModel_MapsTheWatchlist()
    {
        // Arrange
        var details = new WatchlistDetails(Guid.NewGuid(), "Long-term holds", []);

        // Act
        var model = WatchlistMapper.ToDetailsViewModel(details);

        // Assert
        model.Id.Should().Be(details.Id);
        model.Name.Should().Be("Long-term holds");
        model.Stocks.Should().BeEmpty();
    }

    [Fact]
    public void ToDetailsViewModel_MapsEachStockForItsRowAndLink()
    {
        // Arrange: 18:00 UTC on Nov 28 is 1:00 PM in New York
        var stock = new WatchlistStock(Guid.NewGuid(), new TickerSymbol("BRK.B"), new ExchangeCode("XNYS"),
            "Berkshire Hathaway Inc.", new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));

        // Act
        var row = WatchlistMapper.ToDetailsViewModel(new WatchlistDetails(Guid.NewGuid(), "Tech", [stock])).Stocks.Single();

        // Assert
        row.StockListingId.Should().Be(stock.StockListingId);
        row.Symbol.Should().Be("BRK.B");
        row.Mic.Should().Be("XNYS");
        row.CompanyName.Should().Be("Berkshire Hathaway Inc.");
        row.ExchangeName.Should().Be("NYSE");
        row.AddedOn.Should().Be("Nov 28, 2026");
    }

    [Fact]
    public void ToDetailsViewModel_ShowsTheNewYorkDateForAddedOn()
    {
        // Arrange: 03:30 UTC on Dec 6 is 10:30 PM on Dec 5 in New York
        var stock = Stock("KO", "XNYS", new DateTimeOffset(2026, 12, 6, 3, 30, 0, TimeSpan.Zero));

        // Act
        var row = WatchlistMapper.ToDetailsViewModel(new WatchlistDetails(Guid.NewGuid(), "Tech", [stock])).Stocks.Single();

        // Assert
        row.AddedOn.Should().Be("Dec 5, 2026");
    }

    [Fact]
    public void ToDetailsViewModel_KeepsTheStocksInTheOrderGiven()
    {
        // Arrange: deliberately not A-Z; the query sorts, and the mapper keeps its order
        var details = new WatchlistDetails(Guid.NewGuid(), "Tech",
            [Stock("MSFT", "XNAS", Created), Stock("AAPL", "XNAS", Created)]);

        // Act
        var model = WatchlistMapper.ToDetailsViewModel(details);

        // Assert
        model.Stocks.Select(row => row.Symbol).Should().Equal("MSFT", "AAPL");
    }

    [Fact]
    public void ToDetailsViewModel_WhenDetailsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => WatchlistMapper.ToDetailsViewModel(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("details");
    }

    private static WatchlistStock Stock(string symbol, string mic, DateTimeOffset addedAtUtc) =>
        new(Guid.NewGuid(), new TickerSymbol(symbol), new ExchangeCode(mic), $"{symbol} Inc.", addedAtUtc);
}
