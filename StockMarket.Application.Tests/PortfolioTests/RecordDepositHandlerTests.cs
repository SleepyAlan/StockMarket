using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Portfolios.RecordDeposit;
using StockMarket.Application.Tests.Helpers;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.PortfolioTests;

/// <summary>
/// The deposit use case over mocked ports: who may record, one answer for a portfolio that's missing or someone
/// else's, the domain's own answer for a deposit it refuses, and one save for one it records.
/// </summary>
public sealed class RecordDepositHandlerTests
{
    // 18:30 UTC on Dec 15 is 1:30 PM in New York, so "today" is Dec 15
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IPortfolioRepository> _repositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly RecordDepositHandler _sut;

    public RecordDepositHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _sut = new RecordDepositHandler(
            _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object, new FixedTimeProvider(Now));
    }

    #region Guards

    [Fact]
    public async Task HandleAsync_WhenCommandIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(null!);

        // Assert
        await act.Should().ThrowExactlyAsync<ArgumentNullException>().WithParameterName("command");
    }

    [Fact]
    public async Task HandleAsync_WhenNoUserIsSignedIn_ThrowsBeforeReadingAnything()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        // Act
        var act = () => _sut.HandleAsync(new RecordDepositCommand(Guid.NewGuid(), 1500m, Today));

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        _repositoryMock.Verify(
            x => x.GetPortfolioByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyNothingSaved();
    }

    #endregion

    #region Portfolio not found

    [Fact]
    public async Task HandleAsync_WhenPortfolioDoesNotExist_ThrowsPortfolioNotFoundException()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for
        var command = new RecordDepositCommand(Guid.NewGuid(), 1500m, Today);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        (await act.Should().ThrowExactlyAsync<PortfolioNotFoundException>())
            .WithMessage($"Portfolio '{command.PortfolioId}' was not found.")
            .Which.PortfolioId.Should().Be(command.PortfolioId);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenPortfolioBelongsToAnotherUser_AnswersAsIfItDidNotExist()
    {
        // Arrange
        var theirs = ArrangePortfolio(ownerId: Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(new RecordDepositCommand(theirs.PortfolioId, 1500m, Today));

        // Assert: word for word what a missing portfolio gets, so the answer can't confirm that the id exists
        await act.Should().ThrowExactlyAsync<PortfolioNotFoundException>()
            .WithMessage($"Portfolio '{theirs.PortfolioId}' was not found.");
        theirs.Transactions.Should().BeEmpty();
        VerifyNothingSaved();
    }

    #endregion

    #region Refused by the domain

    [Fact]
    public async Task HandleAsync_WithADateTheDomainRefuses_LetsItsExceptionThroughAndSavesNothing()
    {
        // Arrange: the fixed clock says Dec 15, so Dec 16 is tomorrow
        var portfolio = ArrangePortfolio();

        // Act
        var act = () => _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500m, Today.AddDays(1)));

        // Assert: the controller turns this one into a message on the date field
        (await act.Should().ThrowExactlyAsync<TransactionDateOutOfRangeException>())
            .Which.Latest.Should().Be(Today);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithAnAmountTheDomainRefuses_LetsItsExceptionThroughAndSavesNothing()
    {
        // Arrange
        var portfolio = ArrangePortfolio();

        // Act
        var act = () => _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 0m, Today));

        // Assert: the form's own rules stop this first, so reaching the handler with it is a bug, not a message
        await act.Should().ThrowExactlyAsync<ArgumentOutOfRangeException>().WithParameterName("amount");
        VerifyNothingSaved();
    }

    #endregion

    #region Recording

    [Fact]
    public async Task HandleAsync_WithAValidDeposit_RecordsTheAmountAndDate()
    {
        // Arrange
        var portfolio = ArrangePortfolio();

        // Act
        await _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500.50m, new DateOnly(2026, 12, 1)));

        // Assert
        var deposit = portfolio.Transactions.Should().ContainSingle().Subject;
        deposit.Type.Should().Be(PortfolioTransactionType.Deposit);
        deposit.Amount.Should().Be(1500.50m);
        deposit.Date.Should().Be(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public async Task HandleAsync_WithAValidDeposit_TakesRecordedAtFromTheTimeProvider()
    {
        // Arrange
        var portfolio = ArrangePortfolio();

        // Act
        await _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500m, Today));

        // Assert: the fixed clock's time, which DateTimeOffset.UtcNow would never give
        portfolio.Transactions.Should().ContainSingle().Which.RecordedAtUtc.Should().Be(Now);
    }

    [Fact]
    public async Task HandleAsync_WithAValidDeposit_ReturnsTheAmountInThePortfoliosCurrency()
    {
        // Arrange: CAD, not USD, so a hard-coded currency can't pass
        var portfolio = ArrangePortfolio(currency: "CAD");

        // Act
        var recorded = await _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500.50m, Today));

        // Assert
        recorded.Should().Be(new Money(1500.50m, new CurrencyCode("CAD")));
    }

    [Fact]
    public async Task HandleAsync_WithAValidDeposit_SavesOnceAfterRecordingIt()
    {
        // Arrange: note how many transactions the portfolio has each time something saves
        var portfolio = ArrangePortfolio();
        var countsAtSave = new List<int>();
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => countsAtSave.Add(portfolio.Transactions.Count))
            .ReturnsAsync(1);

        // Act
        await _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500m, Today));

        // Assert: one save, with the deposit already there
        countsAtSave.Should().Equal(1);
    }

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToTheLoadAndTheSave()
    {
        // Arrange
        var portfolio = ArrangePortfolio();
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500m, Today), cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetPortfolioByIdAsync(portfolio.PortfolioId, cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenSavingFails_LetsTheExceptionPropagate()
    {
        // Arrange: such as two deposits at once taking the same sequence number; the handler doesn't hide it
        var portfolio = ArrangePortfolio();
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Save failed."));

        // Act
        var act = () => _sut.HandleAsync(new RecordDepositCommand(portfolio.PortfolioId, 1500m, Today));

        // Assert
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    #endregion

    #region Helpers

    /// <summary>A portfolio the repository finds by its id. The signed-in user owns it by default.</summary>
    private Portfolio ArrangePortfolio(Guid? ownerId = null, string currency = "USD")
    {
        var portfolio = new Portfolio(ownerId ?? _userId, "Retirement", new CurrencyCode(currency), Now);
        _repositoryMock
            .Setup(x => x.GetPortfolioByIdAsync(portfolio.PortfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(portfolio);
        return portfolio;
    }

    private void VerifyNothingSaved() =>
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}
