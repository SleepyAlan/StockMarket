using FluentAssertions;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Portfolios;

namespace StockMarket.Web.Tests.Mapping;

public sealed class PortfolioMapperTests
{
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

    private static PortfolioSummary Summary(string name, DateTimeOffset createdAtUtc) =>
        new(Guid.NewGuid(), name, createdAtUtc);
}
