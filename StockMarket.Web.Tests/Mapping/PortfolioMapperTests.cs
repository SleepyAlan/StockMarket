using FluentAssertions;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Portfolios;
using System.Globalization;

namespace StockMarket.Web.Tests.Mapping;

public sealed class PortfolioMapperTests
{
    // 18:30 UTC on Dec 10 is 1:30 PM in New York, the same calendar day
    private static readonly DateTimeOffset Created = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 12, 15);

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
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("CAD"), Created, []);

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Should().BeEquivalentTo(new { Name = "Retirement", CreatedOn = "Dec 10, 2026", Currency = "CAD" });
    }

    [Fact]
    public void ToDetailsViewModel_CarriesTheIdForTheDepositLink()
    {
        // Arrange
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), Created, []);

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Id.Should().Be(details.Id);
    }

    [Fact]
    public void ToDetailsViewModel_ShowsTheNewYorkDateForCreatedOn()
    {
        // Arrange: 03:30 UTC on Dec 6 is 10:30 PM on Dec 5 in New York
        var createdAt = new DateTimeOffset(2026, 12, 6, 3, 30, 0, TimeSpan.Zero);
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), createdAt, []);

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.CreatedOn.Should().Be("Dec 5, 2026");
    }

    [Fact]
    public void ToDetailsViewModel_MapsEachTransactionForItsRow()
    {
        // Arrange: the date is already a New York calendar date, so it's shown as it is. Converted from midnight UTC,
        // it would say Nov 30.
        var details = DetailsWith(Deposit(1500.5m, new DateOnly(2026, 12, 1)));

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Transactions.Select(row => (row.Date, row.Type, row.Amount))
            .Should().Equal(("Dec 1, 2026", "Deposit", "$1,500.50"));
    }

    [Fact]
    public void ToDetailsViewModel_ShowsAmountsInThePortfoliosCurrency()
    {
        // Arrange: CAD, not USD, so a hard-coded currency can't pass; only US dollars get a "$"
        var details = DetailsWith(Deposit(1500.50m, Today)) with { Currency = new CurrencyCode("CAD") };

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Transactions.Single().Amount.Should().Be("1,500.50");
    }

    [Fact]
    public void ToDetailsViewModel_KeepsTheTransactionsInTheOrderGiven()
    {
        // Arrange: deliberately not by date; the query sorts, and the mapper keeps its order
        var details = DetailsWith(
            Deposit(100m, new DateOnly(2026, 12, 5)),
            Deposit(200m, new DateOnly(2026, 12, 8)),
            Deposit(300m, new DateOnly(2026, 12, 1)));

        // Act
        var model = PortfolioMapper.ToDetailsViewModel(details);

        // Assert
        model.Transactions.Select(row => row.Amount).Should().Equal("$100.00", "$200.00", "$300.00");
    }

    [Fact]
    public void ToDetailsViewModel_WithNoTransactions_HasAnEmptyList()
    {
        // Act
        var model = PortfolioMapper.ToDetailsViewModel(DetailsWith());

        // Assert: empty, not null, is what makes the page say there are none yet
        model.Transactions.Should().BeEmpty();
    }

    [Fact]
    public void ToDetailsViewModel_OnAServerSetToGerman_ShowsTheSameRow()
    {
        // Arrange: German would write the amount 1.500,50 and shorten December to "Dez"
        var details = DetailsWith(Deposit(1500.50m, new DateOnly(2026, 12, 1)));
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        try
        {
            // Act
            var row = PortfolioMapper.ToDetailsViewModel(details).Transactions.Single();

            // Assert
            (row.Date, row.Type, row.Amount).Should().Be(("Dec 1, 2026", "Deposit", "$1,500.50"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ToDetailsViewModel_WhenDetailsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PortfolioMapper.ToDetailsViewModel(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("details");
    }

    [Fact]
    public void ToDepositViewModel_MapsThePortfoliosIdNameAndCurrencyCode()
    {
        // Arrange: CAD, not USD, so a hard-coded currency can't pass
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("CAD"), Created, []);

        // Act
        var model = PortfolioMapper.ToDepositViewModel(details, new RecordDepositInput(), Today);

        // Assert
        model.PortfolioId.Should().Be(details.Id);
        model.PortfolioName.Should().Be("Retirement");
        model.Currency.Should().Be("CAD");
    }

    [Fact]
    public void ToDepositViewModel_AllowsDatesFromTheDomainsEarliestToToday()
    {
        // Arrange
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), Created, []);

        // Act
        var model = PortfolioMapper.ToDepositViewModel(details, new RecordDepositInput(), Today);

        // Assert
        model.EarliestDate.Should().Be(PortfolioTransaction.EarliestDate);
        model.LatestDate.Should().Be(Today);
    }

    [Fact]
    public void ToDepositViewModel_PassesTheFormInputThrough()
    {
        // Arrange: after a failed post this is the input as posted, so the form shows it again
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), Created, []);
        var deposit = new RecordDepositInput { Amount = 1500m, Date = Today.AddDays(-1) };

        // Act
        var model = PortfolioMapper.ToDepositViewModel(details, deposit, Today);

        // Assert
        model.Deposit.Should().BeSameAs(deposit);
    }

    [Fact]
    public void ToDepositViewModel_WhenDetailsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PortfolioMapper.ToDepositViewModel(null!, new RecordDepositInput(), Today);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("details");
    }

    [Fact]
    public void ToDepositViewModel_WhenDepositIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        var details = new PortfolioDetails(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), Created, []);

        // Act
        var act = () => PortfolioMapper.ToDepositViewModel(details, null!, Today);

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("deposit");
    }

    private static PortfolioSummary Summary(string name, DateTimeOffset createdAtUtc) =>
        new(Guid.NewGuid(), name, createdAtUtc);

    /// <summary>A USD portfolio's details with these transactions, in this order.</summary>
    private static PortfolioDetails DetailsWith(params PortfolioTransactionSummary[] transactions) =>
        new(Guid.NewGuid(), "Retirement", new CurrencyCode("USD"), Created, transactions);

    private static PortfolioTransactionSummary Deposit(decimal amount, DateOnly date) =>
        new(date, PortfolioTransactionType.Deposit, amount);
}
