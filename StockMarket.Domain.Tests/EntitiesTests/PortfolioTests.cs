using FluentAssertions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Domain.Tests.EntitiesTests;

public sealed class PortfolioTests
{
    private static readonly CurrencyCode Usd = new("USD");
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    #region Constructor: what it stores

    [Fact]
    public void Constructor_WithValidArguments_StoresTheOwnerNameAndCurrency()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var portfolio = new Portfolio(userId, "Retirement", Usd, CreatedAt);

        // Assert
        portfolio.UserId.Should().Be(userId);
        portfolio.Name.Should().Be("Retirement");
        portfolio.Currency.Should().Be(Usd);
    }

    [Fact]
    public void Constructor_WithValidArguments_CreatesAVersion7Id()
    {
        // Act
        var portfolio = NewPortfolio();

        // Assert: the domain makes its own ids, time-ordered like every other entity's
        portfolio.PortfolioId.Should().NotBe(Guid.Empty);
        portfolio.PortfolioId.Version.Should().Be(7);
    }

    [Fact]
    public void Constructor_CalledTwice_CreatesDifferentIds()
    {
        // Act
        var first = NewPortfolio();
        var second = NewPortfolio();

        // Assert
        first.PortfolioId.Should().NotBe(second.PortfolioId);
    }

    [Fact]
    public void Constructor_WithAUtcTime_StoresItAsCreatedAtUtc()
    {
        // Act
        var portfolio = NewPortfolio(createdAt: CreatedAt);

        // Assert
        portfolio.CreatedAtUtc.Should().Be(CreatedAt);
        portfolio.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Constructor_WithATimeAtAnotherOffset_StoresTheSameInstantInUtc()
    {
        // Arrange: 11:30 AM in Edmonton (UTC-7) is 18:30 UTC
        var edmontonTime = new DateTimeOffset(2026, 12, 10, 11, 30, 0, TimeSpan.FromHours(-7));

        // Act
        var portfolio = NewPortfolio(createdAt: edmontonTime);

        // Assert: comparing DateTimeOffsets ignores the offset, so it gets a check of its own
        portfolio.CreatedAtUtc.Should().Be(CreatedAt);
        portfolio.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
    }

    #endregion

    #region Constructor: the name

    [Fact]
    public void Constructor_WithSurroundingSpaces_TrimsTheName()
    {
        // Act
        var portfolio = NewPortfolio("  Retirement  ");

        // Assert
        portfolio.Name.Should().Be("Retirement");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithMissingName_ThrowsArgumentException(string? name)
    {
        // Act
        Action act = () => NewPortfolio(name!);

        // Assert: null throws ArgumentNullException, a subclass, which Throw<ArgumentException> accepts
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("name");
    }

    [Fact]
    public void Constructor_WithNameAtMaxLength_KeepsIt()
    {
        // Arrange
        var name = new string('a', Portfolio.NameMaxLength);

        // Act
        var portfolio = NewPortfolio(name);

        // Assert
        portfolio.Name.Should().Be(name);
    }

    [Fact]
    public void Constructor_WithMaxLengthNameAndSurroundingSpaces_KeepsTheTrimmedName()
    {
        // Arrange: spaces around the name don't count toward the limit
        var name = new string('a', Portfolio.NameMaxLength);

        // Act
        var portfolio = NewPortfolio("  " + name + "  ");

        // Assert
        portfolio.Name.Should().Be(name);
    }

    [Fact]
    public void Constructor_WithNameOverMaxLength_ThrowsArgumentException()
    {
        // Act
        Action act = () => NewPortfolio(new string('a', Portfolio.NameMaxLength + 1));

        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("name");
    }

    [Fact]
    public void NameMaxLength_Is100()
    {
        // Assert: the column, the form's maxlength and its message all read this constant
        Portfolio.NameMaxLength.Should().Be(100);
    }

    #endregion

    #region Constructor: the other arguments

    [Fact]
    public void Constructor_WithEmptyUserId_ThrowsArgumentException()
    {
        // Act
        Action act = () => new Portfolio(Guid.Empty, "Retirement", Usd, CreatedAt);

        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("userId");
    }

    [Fact]
    public void Constructor_WithNullCurrency_ThrowsArgumentNullException()
    {
        // Act
        Action act = () => new Portfolio(Guid.NewGuid(), "Retirement", null!, CreatedAt);

        // Assert
        act.Should().ThrowExactly<ArgumentNullException>().Which.ParamName.Should().Be("currency");
    }

    #endregion

    private static Portfolio NewPortfolio(string name = "Retirement", DateTimeOffset? createdAt = null) =>
        new(Guid.NewGuid(), name, Usd, createdAt ?? CreatedAt);
}
