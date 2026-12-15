using FluentAssertions;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Portfolios;

namespace StockMarket.Web.Tests.Mapping;

public sealed class PortfolioMapperTests
{
    // 18:30 UTC on Dec 10 is 1:30 PM in New York, the same calendar day
    private static readonly DateTimeOffset Created = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ToIndexViewModel_MapsEachPortfolioInTheOrderGiven()
    {
        // Arrange: deliberately not A to Z; the query sorts, and the mapper keeps its order
        var summaries = new[]
        {
            Summary("Retirement", new DateTimeOffset(2026, 12, 5, 15, 30, 0, TimeSpan.Zero)),
            Summary("Brokerage", new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero))
        };

        // Act
        var model = PortfolioMapper.ToIndexViewModel(summaries, new CreatePortfolioInput());

        // Assert
        model.Portfolios.Select(row => (row.Name, row.CreatedOn)).Should().Equal(
            ("Retirement", "Dec 5, 2026"),
            ("Brokerage", "Nov 28, 2026"));
    }

    [Fact]
    public void ToIndexViewModel_ShowsTheNewYorkDateForCreatedOn()
    {
        // Arrange: 03:30 UTC on Dec 6 is 10:30 PM on Dec 5 in New York
        var summaries = new[] { Summary("Retirement", new DateTimeOffset(2026, 12, 6, 3, 30, 0, TimeSpan.Zero)) };

        // Act
        var model = PortfolioMapper.ToIndexViewModel(summaries, new CreatePortfolioInput());

        // Assert
        model.Portfolios.Single().CreatedOn.Should().Be("Dec 5, 2026");
    }

    [Fact]
    public void ToIndexViewModel_CarriesEachPortfoliosIdForItsLink()
    {
        // Arrange
        var summaries = new[] { Summary("Retirement", Created), Summary("Brokerage", Created) };

        // Act
        var model = PortfolioMapper.ToIndexViewModel(summaries, new CreatePortfolioInput());

        // Assert
        model.Portfolios.Select(row => row.Id).Should().Equal(summaries.Select(summary => summary.Id));
    }

    [Fact]
    public void ToIndexViewModel_WithNoPortfolios_HasAnEmptyList()
    {
        // Act
        var model = PortfolioMapper.ToIndexViewModel(Array.Empty<PortfolioSummary>(), new CreatePortfolioInput());

        // Assert
        model.Portfolios.Should().BeEmpty();
    }

    [Fact]
    public void ToIndexViewModel_PassesTheFormInputThrough()
    {
        // Arrange: after a failed post this is the input as posted, so the form shows it again
        var input = new CreatePortfolioInput { Name = "Retirement" };

        // Act
        var model = PortfolioMapper.ToIndexViewModel(Array.Empty<PortfolioSummary>(), input);

        // Assert
        model.NewPortfolio.Should().BeSameAs(input);
    }

    [Fact]
    public void ToIndexViewModel_WhenPortfoliosIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PortfolioMapper.ToIndexViewModel(null!, new CreatePortfolioInput());

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("portfolios");
    }

    [Fact]
    public void ToIndexViewModel_WhenNewPortfolioIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PortfolioMapper.ToIndexViewModel(Array.Empty<PortfolioSummary>(), null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("newPortfolio");
    }

    [Fact]
    public void ToDetailsViewModel_MapsTheNameCreatedDateAndCurrencyCode()
    {
        // Arrange: CAD, not USD: the create handler picks the currency, and the mapper only shows it
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("CAD"), Created);

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Should().BeEquivalentTo(new { Name = "Retirement", CreatedOn = "Dec 10, 2026", Currency = "CAD" });
    }

    [Fact]
    public void ToDetailsViewModel_ShowsTheNewYorkDateForCreatedOn()
    {
        // Arrange: 03:30 UTC on Dec 6 is 10:30 PM on Dec 5 in New York
        var createdAt = new DateTimeOffset(2026, 12, 6, 3, 30, 0, TimeSpan.Zero);
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), createdAt);

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.CreatedOn.Should().Be("Dec 5, 2026");
    }

    [Fact]
    public void ToDetailsViewModel_WhenDetailsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PortfolioMapper.ToDetailsViewModel(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("details");
    }

    private static PortfolioSummary Summary(string name, DateTimeOffset createdAtUtc) =>
        new(Guid.NewGuid(), name, createdAtUtc);
}
