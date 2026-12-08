using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;

namespace StockMarket.Application.Tests.WatchlistTests;

/// <summary>
/// The remove use case over mocked ports: who may remove, one answer for a watchlist that's missing or someone else's,
/// the domain's own answer for a stock that isn't in it, and saving only when something was removed.
/// </summary>
public sealed class RemoveStockFromWatchlistHandlerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IWatchlistRepository> _repositoryMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly RemoveStockFromWatchlistHandler _sut;

    public RemoveStockFromWatchlistHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _sut = new RemoveStockFromWatchlistHandler(
            _repositoryMock.Object, _currentUserMock.Object, _unitOfWorkMock.Object);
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
    public async Task HandleAsync_WhenUserIsNotAuthenticated_ThrowsBeforeReadingAnything()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);
        var command = new RemoveStockFromWatchlistCommand(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        _repositoryMock.Verify(
            x => x.GetWatchlistByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyNothingSaved();
    }

    #endregion

    #region Watchlist not found

    [Fact]
    public async Task HandleAsync_WhenWatchlistDoesNotExist_ThrowsWatchlistNotFoundException()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for
        var command = new RemoveStockFromWatchlistCommand(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        (await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>())
            .WithMessage($"Watchlist '{command.WatchlistId}' was not found.")
            .Which.WatchlistId.Should().Be(command.WatchlistId);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenWatchlistBelongsToAnotherUser_AnswersAsIfItDidNotExist()
    {
        // Arrange: someone else's watchlist that does hold the stock
        var stockListingId = Guid.NewGuid();
        var theirs = new Watchlist(Guid.NewGuid(), "Their list");
        theirs.AddStock(stockListingId);
        ArrangeWatchlist(theirs);
        var command = new RemoveStockFromWatchlistCommand(theirs.WatchlistId, stockListingId);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert: word for word what a missing watchlist gets, so the answer can't confirm that the id exists
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>()
            .WithMessage($"Watchlist '{theirs.WatchlistId}' was not found.");
        theirs.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithTheAllZerosWatchlistId_AsksTheRepositoryAndThrowsWatchlistNotFoundException()
    {
        // Arrange: no shortcut for Guid.Empty; it's an id that matches nothing, like any other
        var command = new RemoveStockFromWatchlistCommand(Guid.Empty, Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>();
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(Guid.Empty, It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Stock not in the watchlist

    [Fact]
    public async Task HandleAsync_WhenStockIsNotInTheWatchlist_ThrowsStockNotInWatchlistException()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist(Guid.NewGuid());
        var command = new RemoveStockFromWatchlistCommand(watchlist.WatchlistId, Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert: the domain's exception, passed through as it is
        var thrown = (await act.Should().ThrowExactlyAsync<StockNotInWatchlistException>()).Which;
        thrown.WatchlistId.Should().Be(watchlist.WatchlistId);
        thrown.StockListingId.Should().Be(command.StockListingId);
        watchlist.Items.Should().HaveCount(1);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithTheAllZerosStockListingId_ThrowsStockNotInWatchlistException()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist(Guid.NewGuid());
        var command = new RemoveStockFromWatchlistCommand(watchlist.WatchlistId, Guid.Empty);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<StockNotInWatchlistException>();
        VerifyNothingSaved();
    }

    #endregion

    #region Removing

    [Fact]
    public async Task HandleAsync_WhenStockIsInTheWatchlist_RemovesOnlyThatStockAndSavesOnce()
    {
        // Arrange
        var kept = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(kept, removed);

        // Act
        await _sut.HandleAsync(new RemoveStockFromWatchlistCommand(watchlist.WatchlistId, removed));

        // Assert
        watchlist.Items.Select(item => item.StockListingId).Should().Equal(kept);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToTheRepositoryAndTheUnitOfWork()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        await _sut.HandleAsync(new RemoveStockFromWatchlistCommand(watchlist.WatchlistId, stockListingId), cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenTheRepositoryThrows_LetsItPropagate()
    {
        // Arrange
        var failure = new TimeoutException("The database didn't answer.");
        _repositoryMock
            .Setup(x => x.GetWatchlistByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        // Act
        var act = () => _sut.HandleAsync(new RemoveStockFromWatchlistCommand(Guid.NewGuid(), Guid.NewGuid()));

        // Assert
        (await act.Should().ThrowExactlyAsync<TimeoutException>()).Which.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task HandleAsync_WhenSavingThrows_LetsItPropagate()
    {
        // Arrange: only the typed exceptions are outcomes; this is what an EF Core misuse looks like
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);
        var failure = new InvalidOperationException("A second operation was started on this context instance.");
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(failure);

        // Act
        var act = () => _sut.HandleAsync(new RemoveStockFromWatchlistCommand(watchlist.WatchlistId, stockListingId));

        // Assert
        (await act.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
    }

    #endregion

    #region Helpers

    /// <summary>One of the signed-in user's watchlists, holding these listings, as the repository returns it.</summary>
    private Watchlist ArrangeOwnWatchlist(params Guid[] stockListingIds)
    {
        var watchlist = new Watchlist(_userId, "Tech");
        foreach (var stockListingId in stockListingIds)
        {
            watchlist.AddStock(stockListingId);
        }

        ArrangeWatchlist(watchlist);
        return watchlist;
    }

    private void ArrangeWatchlist(Watchlist watchlist) =>
        _repositoryMock
            .Setup(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(watchlist);

    private void VerifyNothingSaved() =>
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}
