using FluentAssertions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;
using StockMarket.Domain.ValueObjects;
using System.Globalization;

namespace StockMarket.Domain.Tests.EntitiesTests;

/// <summary>
/// Recording deposits, all through <see cref="Portfolio.RecordDeposit"/>: the transaction's own factory method is
/// internal, so the portfolio is the only way in.
/// </summary>
public sealed class PortfolioDepositTests
{
    private static readonly CurrencyCode Usd = new("USD");

    // 18:30 UTC on Dec 15 is 1:30 PM in New York, so "today" is Dec 15
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);

    #region What it stores

    [Fact]
    public void Transactions_OfANewPortfolio_AreEmpty()
    {
        // Act
        var portfolio = NewPortfolio();

        // Assert
        portfolio.Transactions.Should().BeEmpty();
    }

    [Fact]
    public void RecordDeposit_WithValidArguments_StoresTheTypeAmountAndDate()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        portfolio.RecordDeposit(Dollars("1500.50"), Today, Now);

        // Assert
        var deposit = portfolio.Transactions.Should().ContainSingle().Subject;
        deposit.Type.Should().Be(PortfolioTransactionType.Deposit);
        deposit.Amount.Should().Be(1500.50m);
        deposit.Date.Should().Be(Today);
    }

    [Fact]
    public void RecordDeposit_WithValidArguments_LinksTheDepositToThePortfolio()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        portfolio.RecordDeposit(Dollars("1500"), Today, Now);

        // Assert
        portfolio.Transactions.Should().ContainSingle().Which.PortfolioId.Should().Be(portfolio.PortfolioId);
    }

    [Fact]
    public void RecordDeposit_WithValidArguments_CreatesAVersion7Id()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        portfolio.RecordDeposit(Dollars("1500"), Today, Now);

        // Assert: the domain makes its own ids, time-ordered like every other entity's
        portfolio.Transactions.Should().ContainSingle().Which.PortfolioTransactionId.Version.Should().Be(7);
    }

    [Fact]
    public void RecordDeposit_WithATimeAtAnotherOffset_StoresTheSameInstantInUtc()
    {
        // Arrange: 11:30 AM in Edmonton (UTC-7) is 18:30 UTC
        var portfolio = NewPortfolio();
        var edmontonTime = new DateTimeOffset(2026, 12, 15, 11, 30, 0, TimeSpan.FromHours(-7));

        // Act
        portfolio.RecordDeposit(Dollars("1500"), Today, edmontonTime);

        // Assert: BeExactly checks the offset as well as the instant
        portfolio.Transactions.Should().ContainSingle().Which.RecordedAtUtc.Should().BeExactly(Now);
    }

    #endregion

    #region Sequence

    [Fact]
    public void RecordDeposit_SeveralTimes_NumbersThemFromOneInTheOrderRecorded()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act: each is dated earlier than the one before, as when catching up on old statements
        portfolio.RecordDeposit(Dollars("300"), Today, Now);
        portfolio.RecordDeposit(Dollars("200"), Today.AddDays(-1), Now);
        portfolio.RecordDeposit(Dollars("100"), Today.AddDays(-2), Now);

        // Assert: the sequence follows the recording, not the dates
        portfolio.Transactions.Select(deposit => (deposit.Sequence, deposit.Amount))
            .Should().BeEquivalentTo([(1, 300m), (2, 200m), (3, 100m)]);
    }

    #endregion

    #region Amount

    [Theory]
    [InlineData("0.01")]
    [InlineData("1500")]
    [InlineData("12.500")] // whole cents: the third decimal is a zero
    [InlineData("999999999.99")]
    public void RecordDeposit_WithAnAmountOfWholeCentsWithinTheLimits_RecordsIt(string amount)
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        portfolio.RecordDeposit(Dollars(amount), Today, Now);

        // Assert
        portfolio.Transactions.Should().ContainSingle().Which.Amount.Should().Be(Dollars(amount).Amount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-50")]
    [InlineData("1000000000")]
    public void RecordDeposit_WithAnAmountOutsideTheLimits_ThrowsArgumentOutOfRangeException(string amount)
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(Dollars(amount), Today, Now);

        // Assert
        act.Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("amount");
    }

    [Theory]
    [InlineData("12.345")]
    [InlineData("0.001")]
    public void RecordDeposit_WithAFractionOfACent_ThrowsArgumentException(string amount)
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(Dollars(amount), Today, Now);

        // Assert: refused rather than rounded, so the ledger never holds an amount nobody entered
        act.Should().ThrowExactly<ArgumentException>().WithParameterName("amount");
    }

    [Fact]
    public void RecordDeposit_WithANullAmount_ThrowsArgumentNullException()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(null!, Today, Now);

        // Assert
        act.Should().ThrowExactly<ArgumentNullException>().WithParameterName("amount");
    }

    [Fact]
    public void RecordDeposit_InAnotherCurrency_ThrowsArgumentException()
    {
        // Arrange: the transaction stores no currency of its own, so a CAD amount would silently become USD
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(new Money(1500m, new CurrencyCode("CAD")), Today, Now);

        // Assert
        act.Should().ThrowExactly<ArgumentException>().WithParameterName("amount");
    }

    #endregion

    #region Date

    [Fact]
    public void RecordDeposit_OnTheEarliestDate_RecordsIt()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        portfolio.RecordDeposit(Dollars("1500"), PortfolioTransaction.EarliestDate, Now);

        // Assert
        portfolio.Transactions.Should().ContainSingle()
            .Which.Date.Should().Be(PortfolioTransaction.EarliestDate);
    }

    [Theory]
    [InlineData(1899, 12, 31)]
    [InlineData(26, 12, 15)] // what a browser's date box posts when the year is typed as 26
    public void RecordDeposit_BeforeTheEarliestDate_ThrowsTransactionDateOutOfRangeException(
        int year, int month, int day)
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(Dollars("1500"), new DateOnly(year, month, day), Now);

        // Assert
        act.Should().ThrowExactly<TransactionDateOutOfRangeException>();
    }

    [Fact]
    public void RecordDeposit_DatedTomorrow_ThrowsWithTheDateAndItsLimits()
    {
        // Arrange
        var portfolio = NewPortfolio();

        // Act
        var act = () => portfolio.RecordDeposit(Dollars("1500"), Today.AddDays(1), Now);

        // Assert: the form builds its message from these three dates
        var exception = act.Should().ThrowExactly<TransactionDateOutOfRangeException>()
            .WithMessage("Transaction date 2026-12-16 is outside 1900-01-01 to 2026-12-15.").Which;
        exception.Date.Should().Be(new DateOnly(2026, 12, 16));
        exception.Earliest.Should().Be(new DateOnly(1900, 1, 1));
        exception.Latest.Should().Be(new DateOnly(2026, 12, 15));
    }

    [Fact]
    public void RecordDeposit_InTheEveningInNewYork_StillEndsAtNewYorksDate()
    {
        // Arrange: 03:30 UTC on Dec 16 is 10:30 PM on Dec 15 in New York
        var portfolio = NewPortfolio();
        var evening = new DateTimeOffset(2026, 12, 16, 3, 30, 0, TimeSpan.Zero);

        // Act: dated Dec 16, which is today in UTC but tomorrow in New York
        var act = () => portfolio.RecordDeposit(Dollars("1500"), new DateOnly(2026, 12, 16), evening);

        // Assert
        act.Should().ThrowExactly<TransactionDateOutOfRangeException>()
            .Which.Latest.Should().Be(new DateOnly(2026, 12, 15));
    }

    #endregion

    #region Rejected deposits and limits

    [Fact]
    public void RecordDeposit_AfterARejectedOne_ContinuesAsIfItNeverHappened()
    {
        // Arrange
        var portfolio = NewPortfolio();
        portfolio.RecordDeposit(Dollars("100"), Today, Now);
        var rejected = () => portfolio.RecordDeposit(Dollars("200"), Today.AddDays(1), Now);
        rejected.Should().Throw<TransactionDateOutOfRangeException>();

        // Act
        portfolio.RecordDeposit(Dollars("300"), Today, Now);

        // Assert: nothing was added, and its sequence number wasn't used up
        portfolio.Transactions.Select(deposit => (deposit.Sequence, deposit.Amount))
            .Should().BeEquivalentTo([(1, 100m), (2, 300m)]);
    }

    [Fact]
    public void Limits_AreTheOnesTheDepositFormStates()
    {
        // Assert: the form's messages spell these out, so changing one means changing its message too
        PortfolioTransaction.AmountDecimalPlaces.Should().Be(2);
        PortfolioTransaction.MaxAmount.Should().Be(999_999_999.99m);
        PortfolioTransaction.EarliestDate.Should().Be(new DateOnly(1900, 1, 1));
    }

    #endregion

    #region Helpers

    private static Portfolio NewPortfolio() => new(Guid.NewGuid(), "Retirement", Usd, Now);

    private static Money Dollars(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Usd);

    #endregion
}
