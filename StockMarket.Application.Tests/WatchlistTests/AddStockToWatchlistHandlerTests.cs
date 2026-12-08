using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Watchlists.AddStockToWatchlist;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;

namespace StockMarket.Application.Tests.WatchlistTests;

/// <summary>
/// The add use case over mocked ports: who may add, one answer for a watchlist that's missing or someone else's, a
/// listing that doesn't exist, the domain's own answer for a stock that's already there, and saving only on success.
/// </summary>
public sealed class AddStockToWatchlistHandlerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IWatchlistRepository> _repositoryMock = new();
    private readonly Mock<IStockListingReader> _stockListingReaderMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly AddStockToWatchlistHandler _sut;

    public AddStockToWatchlistHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _sut = new AddStockToWatchlistHandler(
            _repositoryMock.Object,
            _stockListingReaderMock.Object,
            _currentUserMock.Object,
            _unitOfWorkMock.Object);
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
        var command = new AddStockToWatchlistCommand(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        _repositoryMock.Verify(
            x => x.GetWatchlistByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyListingNeverChecked();
        VerifyNothingSaved();
    }

    #endregion

    #region Watchlist not found

    [Fact]
    public async Task HandleAsync_WhenWatchlistDoesNotExist_ThrowsWatchlistNotFoundExceptionWithoutCheckingTheListing()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for
        var command = new AddStockToWatchlistCommand(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        (await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>())
            .WithMessage($"Watchlist '{command.WatchlistId}' was not found.")
            .Which.WatchlistId.Should().Be(command.WatchlistId);
        VerifyListingNeverChecked();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenWatchlistBelongsToAnotherUser_AnswersAsIfItDidNotExist()
    {
        // Arrange: someone else's watchlist, and a listing that does exist
        var theirs = new Watchlist(Guid.NewGuid(), "Their list");
        ArrangeWatchlist(theirs);
        var stockListingId = ArrangeListingExists();
        var command = new AddStockToWatchlistCommand(theirs.WatchlistId, stockListingId);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert: word for word what a missing watchlist gets, so the answer can't confirm that the id exists
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>()
            .WithMessage($"Watchlist '{theirs.WatchlistId}' was not found.");
        theirs.Items.Should().BeEmpty();
        VerifyListingNeverChecked();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithTheAllZerosWatchlistId_AsksTheRepositoryAndThrowsWatchlistNotFoundException()
    {
        // Arrange: no shortcut for Guid.Empty; it's an id that matches nothing, like any other
        var command = new AddStockToWatchlistCommand(Guid.Empty, ArrangeListingExists());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>();
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(Guid.Empty, It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Listing not found

    [Fact]
    public async Task HandleAsync_WhenStockListingDoesNotExist_ThrowsStockListingNotFoundException()
    {
        // Arrange: the reader mock answers false for any id it wasn't set up for
        var watchlist = ArrangeOwnWatchlist();
        var command = new AddStockToWatchlistCommand(watchlist.WatchlistId, Guid.NewGuid());

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        (await act.Should().ThrowExactlyAsync<StockListingNotFoundException>())
            .WithMessage($"Stock listing '{command.StockListingId}' was not found.")
            .Which.StockListingId.Should().Be(command.StockListingId);
        watchlist.Items.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithTheAllZerosStockListingId_AsksTheReaderAndThrowsStockListingNotFoundException()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var command = new AddStockToWatchlistCommand(watchlist.WatchlistId, Guid.Empty);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<StockListingNotFoundException>();
        _stockListingReaderMock.Verify(
            x => x.StockListingExistsByIdAsync(Guid.Empty, It.IsAny<CancellationToken>()), Times.Once);
        VerifyNothingSaved();
    }

    #endregion

    #region Already in the watchlist

    [Fact]
    public async Task HandleAsync_WhenStockIsAlreadyInTheWatchlist_ThrowsStockAlreadyInWatchlistException()
    {
        // Arrange
        var stockListingId = ArrangeListingExists();
        var watchlist = ArrangeOwnWatchlist(stockListingId);
        var command = new AddStockToWatchlistCommand(watchlist.WatchlistId, stockListingId);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert: the domain's exception, passed through as it is
        var thrown = (await act.Should().ThrowExactlyAsync<StockAlreadyInWatchlistException>()).Which;
        thrown.WatchlistId.Should().Be(watchlist.WatchlistId);
        thrown.StockListingId.Should().Be(stockListingId);
        watchlist.Items.Should().ContainSingle();
        VerifyNothingSaved();
    }

    #endregion

    #region Adding

    [Fact]
    public async Task HandleAsync_WithAnExistingListing_AddsItAndSavesOnce()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var stockListingId = ArrangeListingExists();

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, stockListingId));

        // Assert
        watchlist.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToEveryPort()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var watchlist = ArrangeOwnWatchlist();
        var stockListingId = ArrangeListingExists();

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, stockListingId), cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, cts.Token), Times.Once);
        _stockListingReaderMock.Verify(x => x.StockListingExistsByIdAsync(stockListingId, cts.Token), Times.Once);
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
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(Guid.NewGuid(), Guid.NewGuid()));

        // Assert
        (await act.Should().ThrowExactlyAsync<TimeoutException>()).Which.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task HandleAsync_WhenTheStockListingReaderThrows_LetsItPropagate()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var failure = new TimeoutException("The database didn't answer.");
        _stockListingReaderMock
            .Setup(x => x.StockListingExistsByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Guid.NewGuid()));

        // Assert
        (await act.Should().ThrowExactlyAsync<TimeoutException>()).Which.Should().BeSameAs(failure);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenSavingThrows_LetsItPropagate()
    {
        // Arrange: only the typed exceptions are outcomes; this is what an EF Core misuse looks like
        var watchlist = ArrangeOwnWatchlist();
        var stockListingId = ArrangeListingExists();
        var failure = new InvalidOperationException("A second operation was started on this context instance.");
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(failure);

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, stockListingId));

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

    /// <summary>A new listing id that the reader says exists.</summary>
    private Guid ArrangeListingExists()
    {
        var stockListingId = Guid.NewGuid();
        _stockListingReaderMock
            .Setup(x => x.StockListingExistsByIdAsync(stockListingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        return stockListingId;
    }

    private void VerifyListingNeverChecked() =>
        _stockListingReaderMock.Verify(
            x => x.StockListingExistsByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    private void VerifyNothingSaved() =>
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}
