using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Application.Features.Watchlists.AddStockToWatchlist;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.WatchlistTests;

/// <summary>
/// The add use case over mocked ports, with the real resolve-or-register: who may add, one answer for a watchlist
/// that's missing or someone else's (given before any stock is looked up), a stored listing added without market data,
/// a new one registered first, a stock that can't be found, the domain's own answer for a stock that's already there,
/// and what gets saved.
/// </summary>
public sealed class AddStockToWatchlistHandlerTests
{
    private static readonly StockReference Apple = Stock("AAPL", "XNAS");

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IWatchlistRepository> _repositoryMock = new();
    private readonly Mock<IStockCatalogRepository> _catalogMock = new();
    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly Mock<ICompanyProfileProvider> _profileProviderMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly AddStockToWatchlistHandler _sut;

    /// <summary>The listing that registration created, when a test's stock was new.</summary>
    private StockListing? _registered;

    public AddStockToWatchlistHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);

        // The real resolve-or-register over mocked ports. Both handlers get the same unit of work, as they share the
        // request's DbContext in the app.
        var resolveOrRegister = new ResolveOrRegisterStockListingHandler(
            _catalogMock.Object, _listingProviderMock.Object, _profileProviderMock.Object, _unitOfWorkMock.Object);

        _sut = new AddStockToWatchlistHandler(
            _repositoryMock.Object, resolveOrRegister, _currentUserMock.Object, _unitOfWorkMock.Object);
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
    public async Task HandleAsync_WhenStockIsNull_ThrowsArgumentNullExceptionBeforeReadingAnything()
    {
        // Arrange
        var command = new AddStockToWatchlistCommand(Guid.NewGuid(), null!);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<ArgumentNullException>().WithParameterName("Stock");
        VerifyWatchlistNeverRead();
        VerifyStockNeverLookedUp();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenUserIsNotAuthenticated_ThrowsBeforeReadingAnything()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);
        var command = new AddStockToWatchlistCommand(Guid.NewGuid(), Apple);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        VerifyWatchlistNeverRead();
        VerifyStockNeverLookedUp();
        VerifyNothingSaved();
    }

    #endregion

    #region Watchlist not found

    [Fact]
    public async Task HandleAsync_WhenWatchlistDoesNotExist_ThrowsWatchlistNotFoundExceptionBeforeLookingUpTheStock()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for
        var command = new AddStockToWatchlistCommand(Guid.NewGuid(), Apple);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        (await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>())
            .WithMessage($"Watchlist '{command.WatchlistId}' was not found.")
            .Which.WatchlistId.Should().Be(command.WatchlistId);
        VerifyStockNeverLookedUp();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenWatchlistBelongsToAnotherUser_AnswersAsIfItDidNotExistAndRegistersNothing()
    {
        // Arrange: someone else's watchlist, and a new stock that would be registered if the add got that far
        var theirs = new Watchlist(Guid.NewGuid(), "Their list");
        ArrangeWatchlist(theirs);
        ArrangeNewListing(Apple);
        var command = new AddStockToWatchlistCommand(theirs.WatchlistId, Apple);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert: word for word what a missing watchlist gets, with no provider call or registration on the way
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>()
            .WithMessage($"Watchlist '{theirs.WatchlistId}' was not found.");
        theirs.Items.Should().BeEmpty();
        VerifyStockNeverLookedUp();
        VerifyNothingRegistered();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithTheAllZerosWatchlistId_AsksTheRepositoryAndThrowsWatchlistNotFoundException()
    {
        // Arrange: no shortcut for Guid.Empty; it's an id that matches nothing, like any other
        var command = new AddStockToWatchlistCommand(Guid.Empty, Apple);

        // Act
        var act = () => _sut.HandleAsync(command);

        // Assert
        await act.Should().ThrowExactlyAsync<WatchlistNotFoundException>();
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(Guid.Empty, It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Stored listing

    [Fact]
    public async Task HandleAsync_WithAStoredListing_AddsItAndSavesOnceWithoutAskingTheProviders()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var stockListingId = ArrangeStoredListing(Apple);

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert
        watchlist.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        VerifyProvidersNeverAsked();
        VerifyNothingRegistered();
    }

    [Fact]
    public async Task HandleAsync_WithAStoredListingWhileMarketDataIsDown_StillAddsIt()
    {
        // Arrange: both providers fail, but a stored listing doesn't need them
        var watchlist = ArrangeOwnWatchlist();
        var stockListingId = ArrangeStoredListing(Apple);
        MarketDataIsDown();

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert
        watchlist.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region New listing

    [Fact]
    public async Task HandleAsync_WithANewListing_RegistersItThenAddsThatListing()
    {
        // Arrange: not stored yet; the catalogue lists it and it has a profile
        var watchlist = ArrangeOwnWatchlist();
        ArrangeNewListing(Apple);

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert: the new item points at the listing that registration just created
        _registered.Should().NotBeNull();
        _registered!.Symbol.Should().Be(Apple.Symbol);
        _registered.Exchange.Should().Be(Apple.Exchange);
        watchlist.Items.Should().ContainSingle().Which.StockListingId.Should().Be(_registered.StockListingId);
    }

    [Fact]
    public async Task HandleAsync_WithANewListing_SavesTheRegistrationFirstAndTheAddAfterIt()
    {
        // Arrange: record how many stocks the watchlist held at each save
        var watchlist = ArrangeOwnWatchlist();
        ArrangeNewListing(Apple);
        var stocksHeldAtEachSave = new List<int>();
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => stocksHeldAtEachSave.Add(watchlist.Items.Count))
            .ReturnsAsync(1);

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert: registration saves on its own, before the stock is in the watchlist; the add saves once, after
        stocksHeldAtEachSave.Should().Equal(0, 1);
    }

    #endregion

    #region Stock not found

    [Fact]
    public async Task HandleAsync_WhenTheStockIsNotListed_ThrowsStockListingNotFoundExceptionAndAddsNothing()
    {
        // Arrange: not stored, and the catalogue doesn't list it (both mocks answer null by default)
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert
        (await act.Should().ThrowExactlyAsync<StockListingNotFoundException>()).Which.Stock.Should().Be(Apple);
        watchlist.Items.Should().BeEmpty();
        VerifyNothingRegistered();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_OnAnUnsupportedExchange_ThrowsStockListingNotFoundExceptionWithoutAskingTheProviders()
    {
        // Arrange: XLON is a well-formed MIC, but not one of the five US exchanges
        var watchlist = ArrangeOwnWatchlist();
        var vodafone = Stock("VOD", "XLON");

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, vodafone));

        // Assert
        (await act.Should().ThrowExactlyAsync<StockListingNotFoundException>()).Which.Stock.Should().Be(vodafone);
        VerifyStockNeverLookedUp();
        VerifyNothingSaved();
    }

    #endregion

    #region Market data down

    [Fact]
    public async Task HandleAsync_WithANewListingWhileMarketDataIsDown_LetsTheFailurePropagateAndAddsNothing()
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var failure = MarketDataIsDown();

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert: passed through as thrown; the controller turns it into a "try again" alert
        (await act.Should().ThrowExactlyAsync<MarketDataUnavailableException>()).Which.Should().BeSameAs(failure);
        watchlist.Items.Should().BeEmpty();
        VerifyNothingRegistered();
        VerifyNothingSaved();
    }

    #endregion

    #region Already in the watchlist

    [Fact]
    public async Task HandleAsync_WhenAlreadyInTheWatchlist_ThrowsStockAlreadyInWatchlistExceptionAndSavesNothing()
    {
        // Arrange
        var stockListingId = ArrangeStoredListing(Apple);
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert: the domain's exception, passed through as it is
        var thrown = (await act.Should().ThrowExactlyAsync<StockAlreadyInWatchlistException>()).Which;
        thrown.WatchlistId.Should().Be(watchlist.WatchlistId);
        thrown.StockListingId.Should().Be(stockListingId);
        watchlist.Items.Should().ContainSingle();
        VerifyProvidersNeverAsked();
        VerifyNothingSaved();
    }

    #endregion

    #region Cancellation and failures

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToEveryPort()
    {
        // Arrange: a new listing, so registration uses every port too
        using var cts = new CancellationTokenSource();
        var watchlist = ArrangeOwnWatchlist();
        ArrangeNewListing(Apple);

        // Act
        await _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple), cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, cts.Token), Times.Once);
        _catalogMock.Verify(x => x.GetListingIdAsync(Apple, cts.Token), Times.AtLeastOnce);
        _listingProviderMock.Verify(x => x.ResolveAsync(Apple, cts.Token), Times.Once);
        _profileProviderMock.Verify(x => x.GetCompanyProfileAsync(Apple, cts.Token), Times.Once);
        _catalogMock.Verify(x => x.AddCompanyAsync(It.IsAny<Company>(), cts.Token), Times.Once);
        _catalogMock.Verify(x => x.AddStockListingAsync(It.IsAny<StockListing>(), cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Exactly(2));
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
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(Guid.NewGuid(), Apple));

        // Assert
        (await act.Should().ThrowExactlyAsync<TimeoutException>()).Which.Should().BeSameAs(failure);
        VerifyStockNeverLookedUp();
    }

    [Fact]
    public async Task HandleAsync_WhenSavingThrows_LetsItPropagate()
    {
        // Arrange: only the typed exceptions are outcomes; this is what an EF Core misuse looks like
        var watchlist = ArrangeOwnWatchlist();
        ArrangeStoredListing(Apple);
        var failure = new InvalidOperationException("A second operation was started on this context instance.");
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(failure);

        // Act
        var act = () => _sut.HandleAsync(new AddStockToWatchlistCommand(watchlist.WatchlistId, Apple));

        // Assert
        (await act.Should().ThrowExactlyAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
    }

    #endregion

    #region Helpers

    private static StockReference Stock(string symbol, string mic) =>
        new(new TickerSymbol(symbol), new ExchangeCode(mic));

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

    /// <summary>A listing that someone already added, so it's stored and has an id. Returns that id.</summary>
    private Guid ArrangeStoredListing(StockReference stock)
    {
        var stockListingId = Guid.NewGuid();
        _catalogMock
            .Setup(x => x.GetListingIdAsync(stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stockListingId);
        return stockListingId;
    }

    /// <summary>
    /// A stock nobody has added: not stored, listed by the catalogue, with a profile. Registering it puts the new
    /// listing in <see cref="_registered"/>.
    /// </summary>
    private void ArrangeNewListing(StockReference stock)
    {
        _listingProviderMock
            .Setup(x => x.ResolveAsync(stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VerifiedStockListing(stock, new CurrencyCode("USD"), stock.Symbol.Value, "Finnhub"));
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(stock, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyProfileResult(
                stock, "Apple Inc", "US", Industry: null, Sector: null, Description: null, WebsiteUrl: null));
        _catalogMock
            .Setup(x => x.AddStockListingAsync(It.IsAny<StockListing>(), It.IsAny<CancellationToken>()))
            .Callback<StockListing, CancellationToken>((listing, _) => _registered = listing)
            .Returns(Task.CompletedTask);
    }

    /// <summary>Both providers fail, as during an outage. Returns the failure they throw.</summary>
    private MarketDataUnavailableException MarketDataIsDown()
    {
        var failure = new MarketDataUnavailableException(
            "Finnhub", MarketDataFailureReason.Unavailable, "Finnhub isn't responding.");
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    private void VerifyWatchlistNeverRead() =>
        _repositoryMock.Verify(
            x => x.GetWatchlistByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    /// <summary>Neither the stored listings nor the providers were asked about any stock.</summary>
    private void VerifyStockNeverLookedUp()
    {
        _catalogMock.Verify(
            x => x.GetListingIdAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyProvidersNeverAsked();
    }

    private void VerifyProvidersNeverAsked()
    {
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        _profileProviderMock.Verify(
            x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNothingRegistered()
    {
        _catalogMock.Verify(x => x.AddCompanyAsync(It.IsAny<Company>(), It.IsAny<CancellationToken>()), Times.Never);
        _catalogMock.Verify(
            x => x.AddStockListingAsync(It.IsAny<StockListing>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNothingSaved() =>
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}
