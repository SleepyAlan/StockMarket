using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;
using StockMarket.Application.Features.Watchlists.AddStockToWatchlist;
using StockMarket.Application.Features.Watchlists.CreateWatchlist;
using StockMarket.Application.Features.Watchlists.GetWatchlistDetails;
using StockMarket.Application.Features.Watchlists.GetWatchlists;
using StockMarket.Application.Features.Watchlists.RemoveStockFromWatchlist;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Controllers;
using StockMarket.Web.Extensions;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Watchlists;
using StockMarket.Web.Tests.Helpers;
using static StockMarket.Web.Tests.Builders.StockDetailsTestData;

namespace StockMarket.Web.Tests.Controller;

public sealed class WatchlistsControllerTests
{
    private const string NameTaken = "You already have a watchlist with this name.";
    private const string StockRemoved = "Stock removed from this watchlist.";
    private const string MsftAddedToTech = "MSFT added to “Tech”."; // U+201C and U+201D, as in the create alert
    private const string MsftAdded = "MSFT added to your watchlist.";
    private const string MsftNotAdded =
        "MSFT wasn't added because stock data isn't available right now. Try again in a minute.";

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IWatchlistQueries> _queriesMock = new();
    private readonly Mock<IWatchlistRepository> _repositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly Mock<IStockCatalogRepository> _catalogMock = new();
    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly Mock<ICompanyProfileProvider> _profileProviderMock = new();
    private readonly ListLogger<WatchlistsController> _logger = new();
    private readonly WatchlistsController _sut;

    public WatchlistsControllerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<WatchlistSummary>());

        // The real handlers over mocked ports, so the controller is tested with what it actually calls.
        var getWatchlists = new GetWatchlistsHandler(_queriesMock.Object, _currentUserMock.Object);
        var createWatchlist = new CreateWatchlistHandler(
            _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object);
        var getWatchlistDetails = new GetWatchlistDetailsHandler(_queriesMock.Object, _currentUserMock.Object);
        var removeStock = new RemoveStockFromWatchlistHandler(
            _repositoryMock.Object, _currentUserMock.Object, _unitOfWorkMock.Object);
        var resolveOrRegister = new ResolveOrRegisterStockListingHandler(
            _catalogMock.Object, _listingProviderMock.Object, _profileProviderMock.Object, _unitOfWorkMock.Object);
        var addStock = new AddStockToWatchlistHandler(
            _repositoryMock.Object, resolveOrRegister, _currentUserMock.Object, _unitOfWorkMock.Object);

        _sut = new WatchlistsController(
            getWatchlists, createWatchlist, getWatchlistDetails, removeStock, addStock, _logger)
        {
            // Alerts go into TempData; the provider only matters when a real request saves them.
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
    }

    #region Attributes

    [Fact]
    public void Controller_RequiresASignedInUser()
    {
        // Assert: on the class, so no action can be left open by mistake
        typeof(WatchlistsController).Should().BeDecoratedWith<AuthorizeAttribute>();
    }

    [Fact]
    public void Controller_IsRoutedAtLowercaseWatchlists()
    {
        // Assert
        typeof(WatchlistsController).Should()
            .BeDecoratedWith<RouteAttribute>(attribute => attribute.Template == "watchlists");
    }

    #endregion

    #region Index

    [Fact]
    public async Task Index_ShowsTheUsersWatchlistsAndAnEmptyForm()
    {
        // Arrange
        ArrangeWatchlists(new WatchlistSummary(Guid.NewGuid(), "Tech", 3, DateTimeOffset.UtcNow));

        // Act
        var result = await _sut.Index(CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: false);
        model.Watchlists.Should().ContainSingle().Which.Name.Should().Be("Tech");
        model.NewWatchlist.Name.Should().BeEmpty();
    }

    [Fact]
    public async Task Index_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.Index(cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetByUserIdAsync(_userId, cts.Token), Times.Once);
    }

    #endregion

    #region Create

    [Fact]
    public async Task Create_WhenInputIsInvalid_ShowsTheListAgainWithoutCreating()
    {
        // Arrange: model binding has already recorded the field's error
        var input = new CreateWatchlistInput { Name = "" };
        _sut.ModelState.AddModelError(nameof(CreateWatchlistInput.Name), "Enter a name for the watchlist.");
        ArrangeWatchlists(new WatchlistSummary(Guid.NewGuid(), "Tech", 3, DateTimeOffset.UtcNow));

        // Act
        var result = await _sut.Create(input, CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: true);
        model.NewWatchlist.Should().BeSameAs(input);
        model.Watchlists.Should().ContainSingle().Which.Name.Should().Be("Tech");
        _repositoryMock.Verify(
            x => x.WatchlistExistsByNameAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task Create_WhenNameIsTaken_ShowsFieldErrorAndTheListAgain()
    {
        // Arrange
        var input = new CreateWatchlistInput { Name = "Tech" };
        _repositoryMock
            .Setup(x => x.WatchlistExistsByNameAsync(_userId, "Tech", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _sut.Create(input, CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: true);
        model.NewWatchlist.Should().BeSameAs(input);
        _sut.ModelState[nameof(CreateWatchlistInput.Name)]!.Errors
            .Select(error => error.ErrorMessage).Should().Equal(NameTaken);
        _queriesMock.Verify(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()), Times.Once);
        VerifyNothingSaved();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithNewName_SavesItAndRedirectsToTheListWithAnAlert()
    {
        // Arrange
        var input = new CreateWatchlistInput { Name = "Tech" };

        // Act
        var result = await _sut.Create(input, CancellationToken.None);

        // Assert
        var redirect = result.Should().BeOfType<RedirectToActionResult>().Subject;
        redirect.ActionName.Should().Be(nameof(WatchlistsController.Index));
        (redirect.ControllerName ?? "Watchlists").Should().Be("Watchlists"); // null means this controller
        _repositoryMock.Verify(
            x => x.AddAsync(It.Is<Watchlist>(w => w.UserId == _userId && w.Name == "Tech"), It.IsAny<CancellationToken>()),
            Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        // U+201C and U+201D around the name, as in the search page's heading
        _sut.TempData.TakeAlerts().Should()
            .Equal(new AlertMessage(AlertLevel.Success, "Watchlist “Tech” created."));
    }

    [Fact]
    public async Task Create_PassesCancellationTokenToTheHandler()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.Create(new CreateWatchlistInput { Name = "Tech" }, cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.WatchlistExistsByNameAsync(_userId, "Tech", cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task Create_WhenTheRepositoryThrowsInvalidOperationException_LetsItPropagate()
    {
        // Arrange: only DuplicateWatchlistNameException means "name taken"; this is what an EF Core misuse looks like
        _repositoryMock
            .Setup(x => x.WatchlistExistsByNameAsync(_userId, "Tech", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("A second operation was started on this context instance."));

        // Act
        var act = () => _sut.Create(new CreateWatchlistInput { Name = "Tech" }, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    #endregion

    #region Details

    [Fact]
    public async Task Details_ForTheUsersWatchlist_ShowsIt()
    {
        // Arrange
        var watchlistId = Guid.NewGuid();
        var stock = new WatchlistStock(Guid.NewGuid(), new TickerSymbol("MSFT"), new ExchangeCode("XNAS"),
            "Microsoft Corporation", new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, watchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WatchlistDetails(watchlistId, "Tech", [stock]));

        // Act
        var result = await _sut.Details(watchlistId, CancellationToken.None);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        (view.ViewName ?? "Details").Should().Be("Details"); // null means the action's own name
        view.StatusCode.Should().BeNull(); // 200
        var model = view.Model.Should().BeOfType<WatchlistDetailsViewModel>().Subject;
        model.Name.Should().Be("Tech");
        model.Stocks.Should().ContainSingle().Which.Symbol.Should().Be("MSFT");
    }

    [Fact]
    public async Task Details_WhenTheQueryFindsNothing_ReturnsNotFound()
    {
        // Arrange: an unknown id and someone else's watchlist both come back null, the mock's default

        // Act
        var result = await _sut.Details(Guid.NewGuid(), CancellationToken.None);

        // Assert: an empty 404, which the status-code page turns into "Page not found"
        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Details_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var watchlistId = Guid.NewGuid();

        // Act
        await _sut.Details(watchlistId, cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetDetailsAsync(_userId, watchlistId, cts.Token), Times.Once);
    }

    #endregion

    #region AddStock

    [Fact]
    public void AddStock_IsAPostToTheStocksSubRouteOfAWatchlist()
    {
        // Assert: the stock travels in the form's fields, so the route names only the watchlist
        typeof(WatchlistsController).GetMethod(nameof(WatchlistsController.AddStock))!
            .Should().BeDecoratedWith<HttpPostAttribute>(attribute => attribute.Template == "{id:guid}/stocks");
    }

    [Fact]
    public async Task AddStock_WithAStoredListing_AddsItAndSavesOnce()
    {
        // Arrange
        var stockListingId = ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert
        watchlist.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddStock_WhenAdded_RedirectsToTheStockPageWithAnAlertNamingTheStockAndTheWatchlist()
    {
        // Arrange
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert: post/redirect/get, back to the page the form was on
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAddedToTech));
    }

    [Fact]
    public async Task AddStock_WithANewListing_RegistersItThenAddsIt()
    {
        // Arrange: nobody has added MSFT yet; the catalogue lists it and it has a profile
        var watchlist = ArrangeOwnWatchlist();
        ArrangeNewListing("MSFT", "Microsoft Corporation");

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        _catalogMock.Verify(
            x => x.AddStockListingAsync(
                It.Is<StockListing>(listing => listing.Symbol.Value == "MSFT"), It.IsAny<CancellationToken>()),
            Times.Once);
        watchlist.Items.Should().ContainSingle();
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAddedToTech));
    }

    [Fact]
    public async Task AddStock_WithLowercaseMicAndSymbol_UsesTheParsedStockForTheRedirectAndTheAlert()
    {
        // Arrange
        var stockListingId = ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "xnas", "msft", "Tech", CancellationToken.None);

        // Assert: the ticker's own uppercase form, never the raw field
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        watchlist.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAddedToTech));
    }

    [Fact]
    public async Task AddStock_WhenTheStockIsAlreadyInTheWatchlist_RedirectsWithTheSameAlertAndSavesNothing()
    {
        // Arrange: a double-click's second POST, or a second tab, finds the stock already added
        var stockListingId = ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAddedToTech));
        watchlist.Items.Should().ContainSingle();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AddStock_ToAWatchlistThatDoesNotExist_ReturnsNotFoundWithoutLookingUpTheStock()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for
        ArrangeNewListing("MSFT", "Microsoft Corporation");

        // Act
        var result = await _sut.AddStock(Guid.NewGuid(), "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert: an empty 404, which the status-code page turns into "Page not found"
        result.Should().BeOfType<NotFoundResult>();
        VerifyStockNeverLookedUp();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AddStock_ToSomeoneElsesWatchlist_ReturnsNotFoundBeforeLookingUpTheStock()
    {
        // Arrange: their watchlist, and a stock that would be registered if the add got that far
        var theirs = new Watchlist(Guid.NewGuid(), "Their list");
        _repositoryMock
            .Setup(x => x.GetWatchlistByIdAsync(theirs.WatchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(theirs);
        ArrangeNewListing("MSFT", "Microsoft Corporation");

        // Act
        var result = await _sut.AddStock(theirs.WatchlistId, "XNAS", "MSFT", "Their list", CancellationToken.None);

        // Assert: the same answer as a watchlist that doesn't exist, given before any market data is asked for
        result.Should().BeOfType<NotFoundResult>();
        theirs.Items.Should().BeEmpty();
        VerifyStockNeverLookedUp();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AddStock_WhenTheStockIsNotListed_ReturnsNotFoundWithoutAnAlert()
    {
        // Arrange: not stored, and the catalogue doesn't list it (both mocks answer null by default)
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "ZZZZ", "Tech", CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFoundResult>();
        watchlist.Items.Should().BeEmpty();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AddStock_OnAnUnsupportedExchange_ReturnsNotFoundWithoutCallingMarketData()
    {
        // Arrange: XLON is a well-formed MIC, but not one of the five US exchanges
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XLON", "VOD", "Tech", CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFoundResult>();
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "MSFT")]
    [InlineData("", "MSFT")]
    [InlineData("XN", "MSFT")] // a MIC has four characters
    [InlineData("XNAS", null)]
    [InlineData("XNAS", "   ")]
    [InlineData("XNAS", "M!SFT")] // '!' can't appear in a ticker
    public async Task AddStock_WhenTheMicOrSymbolIsMalformed_ReturnsBadRequestWithoutReadingAnything(
        string? mic, string? symbol)
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, mic, symbol, "Tech", CancellationToken.None);

        // Assert: an empty 400, which the status-code page turns into "Bad request"
        result.Should().BeOfType<BadRequestResult>();
        _repositoryMock.Verify(
            x => x.GetWatchlistByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyStockNeverLookedUp();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Fact]
    public async Task AddStock_WhenMarketDataIsDown_RedirectsToTheStockPageWithAWarningAndAddsNothing()
    {
        // Arrange: a stock nobody has added, so adding it needs the catalogue, which is down
        var watchlist = ArrangeOwnWatchlist();
        ListingCheckFails(MarketDataFailureReason.Unavailable);

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert: not an error page; the stock page, with a warning saying what didn't happen
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Warning, MsftNotAdded));
        watchlist.Items.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AddStock_WhenOnlyCompanyProfilesAreDown_WarnsTheSameWay()
    {
        // Arrange: the catalogue lists the stock, but registering it also needs its profile
        var watchlist = ArrangeOwnWatchlist();
        _listingProviderMock
            .Setup(x => x.ResolveAsync(Stock("MSFT", "XNAS"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Listing("MSFT", "XNAS", name: "MICROSOFT CORP"));
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(Failure(MarketDataFailureReason.RateLimited));

        // Act
        var result = await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert
        AssertRedirectsToStockPage(result, "XNAS", "MSFT");
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Warning, MsftNotAdded));
        watchlist.Items.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.RateLimited, LogLevel.Warning)]
    [InlineData(MarketDataFailureReason.AccessDenied, LogLevel.Error)] // a key or plan problem needs a person
    public async Task AddStock_WhenMarketDataIsDown_LogsTheFailureByReason(
        MarketDataFailureReason reason, LogLevel expectedLevel)
    {
        // Arrange
        var watchlist = ArrangeOwnWatchlist();
        var failure = ListingCheckFails(reason);

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert: through the shared logging rule, named for this operation
        var entry = _logger.Entries.Should().ContainSingle(e => ReferenceEquals(e.Exception, failure)).Which;
        entry.Level.Should().Be(expectedLevel);
        entry.Message.Should().StartWith("Add stock to watchlist ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AddStock_WithoutAWatchlistName_UsesTheGenericAlert(string? watchlistName)
    {
        // Arrange: the name is display text from the form; the stock is still added to the watchlist in the URL
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", watchlistName, CancellationToken.None);

        // Assert
        watchlist.Items.Should().ContainSingle();
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAdded));
    }

    [Fact]
    public async Task AddStock_WithANameLongerThanAnyWatchlistName_UsesTheGenericAlert()
    {
        // Arrange: one character over Watchlist.NameMaxLength
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();
        var name = new string('n', Watchlist.NameMaxLength + 1);

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", name, CancellationToken.None);

        // Assert
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, MsftAdded));
    }

    [Fact]
    public async Task AddStock_WithANameOfTheMaximumLength_NamesIt()
    {
        // Arrange: the longest name a watchlist can have
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();
        var name = new string('n', Watchlist.NameMaxLength);

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", name, CancellationToken.None);

        // Assert
        _sut.TempData.TakeAlerts().Should()
            .Equal(new AlertMessage(AlertLevel.Success, $"MSFT added to “{name}”."));
    }

    [Fact]
    public async Task AddStock_PassesCancellationTokenToTheHandler()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();

        // Act
        await _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, cts.Token), Times.Once);
        _catalogMock.Verify(x => x.GetListingIdAsync(Stock("MSFT", "XNAS"), cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task AddStock_WhenSavingThrowsInvalidOperationException_LetsItPropagateWithoutAnAlert()
    {
        // Arrange: only the typed exceptions are outcomes; this is what an EF Core misuse looks like
        ArrangeStoredListing("MSFT");
        var watchlist = ArrangeOwnWatchlist();
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("A second operation was started on this context instance."));

        // Act
        var act = () => _sut.AddStock(watchlist.WatchlistId, "XNAS", "MSFT", "Tech", CancellationToken.None);

        // Assert: the alert is added only after the add has succeeded
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    #endregion

    #region RemoveStock

    [Fact]
    public void RemoveStock_IsAPostToTheStocksSubRouteOfAWatchlist()
    {
        // Assert: HTML forms can only GET and POST, so removing is a POST to its own sub-route
        typeof(WatchlistsController).GetMethod(nameof(WatchlistsController.RemoveStock))!
            .Should().BeDecoratedWith<HttpPostAttribute>(
                attribute => attribute.Template == "{id:guid}/stocks/{stockListingId:guid}/remove");
    }

    [Fact]
    public async Task RemoveStock_FromTheUsersWatchlist_RemovesOnlyThatStockAndSaves()
    {
        // Arrange
        var kept = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(kept, removed);

        // Act
        await _sut.RemoveStock(watchlist.WatchlistId, removed, "MSFT", CancellationToken.None);

        // Assert
        watchlist.Items.Select(item => item.StockListingId).Should().Equal(kept);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemoveStock_FromTheUsersWatchlist_RedirectsBackToItWithAnAlertNamingTheStock()
    {
        // Arrange
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        var result = await _sut.RemoveStock(watchlist.WatchlistId, stockListingId, "MSFT", CancellationToken.None);

        // Assert: post/redirect/get, back to the same watchlist's page
        AssertRedirectsToDetails(result, watchlist.WatchlistId);
        _sut.TempData.TakeAlerts().Should()
            .Equal(new AlertMessage(AlertLevel.Success, "MSFT removed from this watchlist."));
    }

    [Fact]
    public async Task RemoveStock_WhenTheStockIsAlreadyGone_RedirectsWithTheSameAlertAndSavesNothing()
    {
        // Arrange: a double-click's second POST, or a second tab, finds the stock already removed
        var watchlist = ArrangeOwnWatchlist(Guid.NewGuid());

        // Act
        var result = await _sut.RemoveStock(watchlist.WatchlistId, Guid.NewGuid(), "MSFT", CancellationToken.None);

        // Assert
        AssertRedirectsToDetails(result, watchlist.WatchlistId);
        _sut.TempData.TakeAlerts().Should()
            .Equal(new AlertMessage(AlertLevel.Success, "MSFT removed from this watchlist."));
        VerifyNothingSaved();
    }

    [Fact]
    public async Task RemoveStock_WhenTheWatchlistDoesNotExist_ReturnsNotFoundWithoutAnAlert()
    {
        // Arrange: the repository mock returns null for any id it wasn't set up for

        // Act
        var result = await _sut.RemoveStock(Guid.NewGuid(), Guid.NewGuid(), "MSFT", CancellationToken.None);

        // Assert: an empty 404, which the status-code page turns into "Page not found"
        result.Should().BeOfType<NotFoundResult>();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task RemoveStock_FromSomeoneElsesWatchlist_ReturnsNotFoundAndLeavesItAlone()
    {
        // Arrange
        var stockListingId = Guid.NewGuid();
        var theirs = new Watchlist(Guid.NewGuid(), "Their list");
        theirs.AddStock(stockListingId);
        _repositoryMock
            .Setup(x => x.GetWatchlistByIdAsync(theirs.WatchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(theirs);

        // Act
        var result = await _sut.RemoveStock(theirs.WatchlistId, stockListingId, "MSFT", CancellationToken.None);

        // Assert: the same answer as a watchlist that doesn't exist
        result.Should().BeOfType<NotFoundResult>();
        theirs.Items.Should().ContainSingle();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")] // 21 characters, one more than a ticker can have
    public async Task RemoveStock_WithoutAUsableSymbol_UsesTheGenericAlert(string? symbol)
    {
        // Arrange: the symbol is display text from the form; the stock is still removed by its listing id
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        await _sut.RemoveStock(watchlist.WatchlistId, stockListingId, symbol, CancellationToken.None);

        // Assert
        watchlist.Items.Should().BeEmpty();
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, StockRemoved));
    }

    [Fact]
    public async Task RemoveStock_WithATwentyCharacterSymbol_NamesIt()
    {
        // Arrange: the longest ticker TickerSymbol accepts
        var symbol = new string('A', 20);
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        await _sut.RemoveStock(watchlist.WatchlistId, stockListingId, symbol, CancellationToken.None);

        // Assert
        _sut.TempData.TakeAlerts().Should()
            .Equal(new AlertMessage(AlertLevel.Success, $"{symbol} removed from this watchlist."));
    }

    [Fact]
    public async Task RemoveStock_PassesCancellationTokenToTheHandler()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);

        // Act
        await _sut.RemoveStock(watchlist.WatchlistId, stockListingId, "MSFT", cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task RemoveStock_WhenSavingThrowsInvalidOperationException_LetsItPropagateWithoutAnAlert()
    {
        // Arrange: only the typed exceptions are outcomes; this is what an EF Core misuse looks like
        var stockListingId = Guid.NewGuid();
        var watchlist = ArrangeOwnWatchlist(stockListingId);
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("A second operation was started on this context instance."));

        // Act
        var act = () => _sut.RemoveStock(watchlist.WatchlistId, stockListingId, "MSFT", CancellationToken.None);

        // Assert: the alert is added only after the removal has succeeded
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    #endregion

    #region Helpers

    private void ArrangeWatchlists(params WatchlistSummary[] watchlists) =>
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(watchlists);

    /// <summary>
    /// The Index view with a 200 and its model. A failed POST must name the view, or MVC looks for Create.cshtml;
    /// the Index action itself may leave the name to MVC.
    /// </summary>
    private static WatchlistIndexViewModel UnwrapIndexView(IActionResult result, bool requireViewName)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        if (requireViewName)
        {
            view.ViewName.Should().Be("Index");
        }
        else
        {
            (view.ViewName ?? "Index").Should().Be("Index"); // null means the action's own name
        }

        view.StatusCode.Should().BeNull(); // 200
        return view.Model.Should().BeOfType<WatchlistIndexViewModel>().Subject;
    }

    /// <summary>One of the signed-in user's watchlists, holding these listings, as the repository returns it.</summary>
    private Watchlist ArrangeOwnWatchlist(params Guid[] stockListingIds)
    {
        var watchlist = new Watchlist(_userId, "Tech");
        foreach (var stockListingId in stockListingIds)
        {
            watchlist.AddStock(stockListingId);
        }

        _repositoryMock
            .Setup(x => x.GetWatchlistByIdAsync(watchlist.WatchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(watchlist);
        return watchlist;
    }

    /// <summary>A redirect to this controller's Details action for <paramref name="watchlistId"/>: /watchlists/{id}.</summary>
    private static void AssertRedirectsToDetails(IActionResult result, Guid watchlistId)
    {
        var redirect = result.Should().BeOfType<RedirectToActionResult>().Subject;
        redirect.ActionName.Should().Be(nameof(WatchlistsController.Details));
        (redirect.ControllerName ?? "Watchlists").Should().Be("Watchlists"); // null means this controller
        redirect.RouteValues!["id"].Should().Be(watchlistId);
    }

    private void VerifyNothingSaved()
    {
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<Watchlist>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>A listing that someone already added, so adding it needs no market data. Returns its id.</summary>
    private Guid ArrangeStoredListing(string symbol, string mic = "XNAS")
    {
        var stockListingId = Guid.NewGuid();
        _catalogMock
            .Setup(x => x.GetListingIdAsync(Stock(symbol, mic), It.IsAny<CancellationToken>()))
            .ReturnsAsync(stockListingId);
        return stockListingId;
    }

    /// <summary>
    /// A stock nobody has added yet: not stored, listed by the catalogue, with a profile, so adding it registers it.
    /// </summary>
    private void ArrangeNewListing(string symbol, string companyName, string mic = "XNAS")
    {
        _listingProviderMock
            .Setup(x => x.ResolveAsync(Stock(symbol, mic), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Listing(symbol, mic, name: companyName.ToUpperInvariant()));
        _profileProviderMock
            .Setup(x => x.GetCompanyProfileAsync(Stock(symbol, mic), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Profile(name: companyName, symbol: symbol, mic: mic));
    }

    /// <summary>The catalogue fails for every stock, as during an outage. Returns the failure it throws.</summary>
    private MarketDataUnavailableException ListingCheckFails(MarketDataFailureReason reason)
    {
        var failure = Failure(reason);
        _listingProviderMock
            .Setup(x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);
        return failure;
    }

    /// <summary>A redirect to the stock's page, /stocks/{mic}/{symbol}: StocksController's Details action.</summary>
    private static void AssertRedirectsToStockPage(IActionResult result, string mic, string symbol)
    {
        var redirect = result.Should().BeOfType<RedirectToActionResult>().Subject;
        redirect.ActionName.Should().Be(nameof(StocksController.Details));
        redirect.ControllerName.Should().Be("Stocks");
        // Compared as text, which is how URL generation reads route values
        Convert.ToString(redirect.RouteValues!["mic"]).Should().Be(mic);
        Convert.ToString(redirect.RouteValues!["symbol"]).Should().Be(symbol);
    }

    /// <summary>Neither the stored listings nor the providers were asked about any stock.</summary>
    private void VerifyStockNeverLookedUp()
    {
        _catalogMock.Verify(
            x => x.GetListingIdAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        _listingProviderMock.Verify(
            x => x.ResolveAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
        _profileProviderMock.Verify(
            x => x.GetCompanyProfileAsync(It.IsAny<StockReference>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
