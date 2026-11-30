using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Features.Stocks.SearchStocks;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Controllers;
using StockMarket.Web.Models.Stocks;

namespace StockMarket.Web.Tests.Controller;

public sealed class StocksControllerTests
{
    private readonly Mock<IStockSearchProvider> _searchProviderMock = new();
    private readonly Mock<IStockListingMetadataProvider> _listingProviderMock = new();
    private readonly StocksController _sut;

    public StocksControllerTests()
    {
        // Nothing verifies unless a test says so with ListedOn.
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<VerifiedStockListing>());

        // The real handler over mocked providers, so the controller is tested with what it actually calls.
        var handler = new SearchStocksHandler(_searchProviderMock.Object, _listingProviderMock.Object);
        _sut = new StocksController(handler, NullLogger<StocksController>.Instance);
    }

    #region Landing and validation

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Index_WhenQueryIsBlank_ShowsLandingWithoutSearching(string? query)
    {
        // Act
        var result = await _sut.Index(new StockSearchInput { Query = query }, CancellationToken.None);

        // Assert
        var (view, model) = Unwrap(result);
        model.Status.Should().Be(StockSearchStatus.Landing);
        view.StatusCode.Should().BeNull(); // 200
        VerifyNoSearch();
    }

    [Fact]
    public async Task Index_WhenModelStateIsInvalid_ShowsTheErrorWithoutSearching()
    {
        // Arrange: unit tests don't run validation attributes, so add the error the binder would have
        _sut.ModelState.AddModelError("q", "Keep searches to 100 characters or fewer.");

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "too long" }, CancellationToken.None);

        // Assert
        var (_, model) = Unwrap(result);
        model.Status.Should().Be(StockSearchStatus.Invalid);
        model.Query.Should().Be("too long");
        model.QueryError.Should().Be("Keep searches to 100 characters or fewer.");
        VerifyNoSearch();
    }

    #endregion

    #region Results

    [Fact]
    public async Task Index_WhenHitIsVerified_ShowsItWithExchangeName()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = Unwrap(result);
        view.StatusCode.Should().BeNull();
        model.Status.Should().Be(StockSearchStatus.Results);

        var item = model.Results.Should().ContainSingle().Subject;
        item.Symbol.Should().Be("AAPL");
        item.CompanyName.Should().Be("APPLE INC");
        item.Mic.Should().Be("XNAS");
        item.ExchangeName.Should().Be("Nasdaq");
        item.SecurityType.Should().Be("Common Stock");
    }

    [Fact]
    public async Task Index_WhenSomeHitsAreUnverified_HidesAndCountsThem()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"), Hit("AAPL.SW", "APPLE INC"));
        ListedOn("AAPL", SupportedExchanges.Nasdaq);

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (_, model) = Unwrap(result);
        model.Results.Should().ContainSingle().Which.Symbol.Should().Be("AAPL");
        model.UnsupportedCount.Should().Be(1);
    }

    [Fact]
    public async Task Index_WhenNothingVerifies_ShowsNoResults()
    {
        // Arrange
        ProviderReturns("apple", Hit("AAPL.SW", "APPLE INC"));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = Unwrap(result);
        view.StatusCode.Should().BeNull();
        model.Status.Should().Be(StockSearchStatus.NoResults);
        model.Results.Should().BeEmpty();
        model.UnsupportedCount.Should().Be(1);
    }

    [Fact]
    public async Task Index_SearchesTheTrimmedQuery()
    {
        // Arrange
        ProviderReturns("apple");

        // Act
        await _sut.Index(new StockSearchInput { Query = "  apple  " }, CancellationToken.None);

        // Assert
        _searchProviderMock.Verify(
            x => x.SearchStocksAsync("apple", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Index_PassesCancellationTokenToTheProvider()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        ProviderReturns("apple");

        // Act
        await _sut.Index(new StockSearchInput { Query = "apple" }, cts.Token);

        // Assert
        _searchProviderMock.Verify(x => x.SearchStocksAsync("apple", cts.Token), Times.Once);
    }

    #endregion

    #region Provider failures

    [Theory]
    [InlineData(MarketDataFailureReason.Unavailable)]
    [InlineData(MarketDataFailureReason.RateLimited)]
    [InlineData(MarketDataFailureReason.AccessDenied)]
    public async Task Index_WhenProviderFails_Returns503WithTheFormKept(MarketDataFailureReason reason)
    {
        // Arrange
        _searchProviderMock
            .Setup(x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException("Finnhub", reason, "Finnhub failed."));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = Unwrap(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        model.Status.Should().Be(StockSearchStatus.Unavailable);
        model.Query.Should().Be("apple");
        model.UnavailableMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Index_WhenVerificationFails_Returns503()
    {
        // Arrange: search works, but the symbol lists can't be loaded
        ProviderReturns("apple", Hit("AAPL", "APPLE INC"));
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(It.IsAny<TickerSymbol>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MarketDataUnavailableException("Finnhub", MarketDataFailureReason.RateLimited, "429"));

        // Act
        var result = await _sut.Index(new StockSearchInput { Query = "apple" }, CancellationToken.None);

        // Assert
        var (view, model) = Unwrap(result);
        view.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        model.UnavailableMessage.Should().StartWith("Search is busy");
    }

    #endregion

    #region Helpers

    private static StockSearchResult Hit(string symbol, string companyName, string? securityType = "Common Stock") =>
        new(new TickerSymbol(symbol), companyName, Exchange: null, Currency: null, SecurityType: securityType);

    private void ProviderReturns(string searchTerm, params StockSearchResult[] hits) =>
        _searchProviderMock
            .Setup(x => x.SearchStocksAsync(searchTerm, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hits);

    private void ListedOn(string symbol, ExchangeCode exchange) =>
        _listingProviderMock
            .Setup(x => x.FindBySymbolAsync(new TickerSymbol(symbol), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new VerifiedStockListing(
                    new StockReference(new TickerSymbol(symbol), exchange), new CurrencyCode("USD"), symbol, "Finnhub")
            });

    private static (ViewResult View, StockSearchViewModel Model) Unwrap(IActionResult result)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        return (view, view.Model.Should().BeOfType<StockSearchViewModel>().Subject);
    }

    private void VerifyNoSearch() =>
        _searchProviderMock.Verify(
            x => x.SearchStocksAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

    #endregion
}