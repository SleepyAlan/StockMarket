using FluentAssertions;
using StockMarket.Application.Common.Models.MarketData;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Stocks.GetStockDetails;
using StockMarket.Web.Mapping;
using StockMarket.Web.Models.Stocks;
using StockMarket.Web.Presentation;
using static StockMarket.Web.Tests.Builders.StockDetailsTestData;

namespace StockMarket.Web.Tests.Mapping;

public sealed class StockDetailsMapperTests
{
    // U+2212 MINUS SIGN, as in MarketFormatTests.
    private const string Minus = "\u2212";

    #region Header

    [Fact]
    public void ToViewModel_WithAProfile_BuildsTheHeaderFromIt()
    {
        // Act
        var header = Map(Result()).Header;

        // Assert
        header.Symbol.Should().Be("AAPL");
        header.Mic.Should().Be("XNAS");
        header.ExchangeName.Should().Be("Nasdaq");
        header.Currency.Should().Be("USD");
        header.DisplayName.Should().Be("Apple Inc");
        header.LogoUrl.Should().Be(AppleLogoUrl);
        header.PageTitle.Should().Be("Apple Inc (AAPL)");
    }

    [Theory]
    [InlineData(MarketDataStatus.Missing)]
    [InlineData(MarketDataStatus.Failed)]
    public void ToViewModel_WithoutAProfile_UsesTheCatalogueNameAndNoLogo(MarketDataStatus profileStatus)
    {
        // Arrange: the usual case for an ETF
        var result = Result(
            listing: Listing("SPY", "ARCX", name: "SPDR S&P 500 ETF TRUST"),
            profile: NotLoaded<CompanyProfileResult>(profileStatus));

        // Act
        var header = Map(result).Header;

        // Assert
        header.DisplayName.Should().Be("SPDR S&P 500 ETF TRUST");
        header.LogoUrl.Should().BeNull();
        header.Initial.Should().Be("S");
        header.PageTitle.Should().Be("SPDR S&P 500 ETF TRUST (SPY)");
    }

    [Fact]
    public void ToViewModel_WhenProfileNameIsBlank_UsesTheCatalogueName()
    {
        // Arrange
        var result = Result(profile: Loaded(Profile(name: "  ")));

        // Act
        var header = Map(result).Header;

        // Assert
        header.DisplayName.Should().Be("APPLE INC");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void ToViewModel_WhenNoNameIsKnown_UsesTheSymbol(string? catalogueName)
    {
        // Arrange
        var result = Result(
            listing: Listing(name: catalogueName),
            profile: NotLoaded<CompanyProfileResult>(MarketDataStatus.Missing));

        // Act
        var header = Map(result).Header;

        // Assert
        header.DisplayName.Should().Be("AAPL");
        header.PageTitle.Should().Be("AAPL");
        header.Initial.Should().Be("A");
    }

    [Theory]
    [InlineData("iShares Core S&P 500 ETF", "I")]
    [InlineData("3M Co", "3")]
    [InlineData("(Example) Holdings", "E")]
    public void ToViewModel_WhenNameStartsUnusually_InitialIsItsFirstLetterOrDigit(string name, string expected)
    {
        // Arrange
        var result = Result(profile: Loaded(Profile(name: name, logoUrl: null)));

        // Act
        var header = Map(result).Header;

        // Assert
        header.Initial.Should().Be(expected);
    }

    #endregion

    #region Quote

    [Fact]
    public void ToViewModel_WhenPriceRose_ShowsTheQuoteWithAnUpChange()
    {
        // Act: the default quote is 278.85 against a previous close of 275.73
        var model = Map(Result());

        // Assert
        model.QuoteStatus.Should().Be(MarketDataStatus.Loaded);
        model.QuoteMessage.Should().BeNull();
        model.Quote.Should().NotBeNull();

        var quote = model.Quote!;
        quote.PriceText.Should().Be("$278.85");
        quote.Currency.Should().Be("USD");
        quote.Change.Should().Be(new PriceChange("+3.12 (+1.13%)", PriceDirection.Up));
        quote.AsOfText.Should().Be("Nov 28, 1:00 PM ET");
        quote.Provider.Should().Be("Finnhub");
    }

    [Fact]
    public void ToViewModel_WhenPriceFell_ShowsADownChange()
    {
        // Arrange
        var result = Result(quote: Loaded(Quote(price: 612.40m, previousClose: 614.25m)));

        // Act
        var quote = Map(result).Quote;

        // Assert
        quote!.Change.Should().Be(new PriceChange($"{Minus}1.85 ({Minus}0.30%)", PriceDirection.Down));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void ToViewModel_WithoutAUsablePreviousClose_ShowsThePriceWithoutAChange(int? previousClose)
    {
        // Arrange
        var result = Result(quote: Loaded(Quote(previousClose: previousClose)));

        // Act
        var quote = Map(result).Quote;

        // Assert
        quote!.PriceText.Should().Be("$278.85");
        quote.Change.Should().BeNull();
    }

    [Theory]
    [InlineData(MarketDataStatus.Missing, "No recent price is available for this listing.")]
    [InlineData(MarketDataStatus.Failed, "The latest price isn't available right now. Try again in a minute.")]
    public void ToViewModel_WhenQuoteIsNotLoaded_HasNoQuoteAndSaysWhy(MarketDataStatus status, string expectedMessage)
    {
        // Arrange
        var result = Result(quote: NotLoaded<StockQuote>(status));

        // Act
        var model = Map(result);

        // Assert
        model.QuoteStatus.Should().Be(status);
        model.Quote.Should().BeNull();
        model.QuoteMessage.Should().Be(expectedMessage);
    }

    #endregion

    #region About

    [Fact]
    public void ToViewModel_WithAFullProfile_ListsEveryRowInOrder()
    {
        // Act
        var about = Map(Result()).About;

        // Assert
        about.ProfileStatus.Should().Be(MarketDataStatus.Loaded);
        about.Note.Should().BeNull();
        about.Rows.Should().Equal(
            new AboutRowViewModel("Industry", "Technology"),
            new AboutRowViewModel("Country", "United States"),
            new AboutRowViewModel("Listed since", "Dec 12, 1980"),
            new AboutRowViewModel("Website", "apple.com", "https://www.apple.com/"),
            new AboutRowViewModel("Exchange", "Nasdaq (XNAS)"),
            new AboutRowViewModel("Currency", "USD"));
    }

    [Theory]
    [InlineData(MarketDataStatus.Missing, "No company profile for this listing. Funds and ETFs usually don't have one.")]
    [InlineData(MarketDataStatus.Failed, "Company details aren't available right now.")]
    public void ToViewModel_WithoutAProfile_ShowsOnlyTheListingRowsAndANote(MarketDataStatus status, string expectedNote)
    {
        // Arrange
        var result = Result(
            listing: Listing("SPY", "ARCX", name: "SPDR S&P 500 ETF TRUST"),
            profile: NotLoaded<CompanyProfileResult>(status));

        // Act
        var about = Map(result).About;

        // Assert
        about.ProfileStatus.Should().Be(status);
        about.Rows.Should().Equal(
            new AboutRowViewModel("Exchange", "NYSE Arca (ARCX)"),
            new AboutRowViewModel("Currency", "USD"));
        about.Note.Should().Be(expectedNote);
    }

    [Fact]
    public void ToViewModel_WhenProfileHasGaps_SkipsThoseRowsWithoutANote()
    {
        // Arrange: a loaded profile with empty fields isn't a missing profile
        var profile = Profile(countryCode: null, industry: null, websiteUrl: null, ipoDate: null);

        // Act
        var about = AboutFor(profile);

        // Assert
        about.Rows.Select(r => r.Label).Should().Equal("Exchange", "Currency");
        about.Note.Should().BeNull();
    }

    [Theory]
    [InlineData("https://www.apple.com/", "apple.com")]
    [InlineData("https://investor.vanguard.com/corporate-portal", "investor.vanguard.com")]
    [InlineData("http://www.example.org/about?lang=en", "example.org")]
    public void ToViewModel_Website_ShowsTheHostAndLinksTheFullUrl(string url, string expectedText)
    {
        // Act
        var row = AboutFor(Profile(websiteUrl: url)).Rows.Single(r => r.Label == "Website");

        // Assert
        row.Value.Should().Be(expectedText);
        row.Url.Should().Be(url);
    }

    [Theory]
    [InlineData("US", "United States")]
    [InlineData("GB", "United Kingdom")]
    [InlineData("Not a country", "Not a country")] // RegionInfo rejects it, so show what the provider sent
    public void ToViewModel_Country_ShowsTheEnglishName(string code, string expected)
    {
        // Act
        var row = AboutFor(Profile(countryCode: code)).Rows.Single(r => r.Label == "Country");

        // Assert
        row.Value.Should().Be(expected);
    }

    #endregion

    #region Watchlists

    [Fact]
    public void ToViewModel_WithoutWatchlists_LeavesThemNull()
    {
        // Act: null means nothing was read, as for a visitor who isn't signed in
        var header = Map(Result()).Header;

        // Assert
        header.Watchlists.Should().BeNull();
        header.InWatchlistsText.Should().BeNull();
    }

    [Fact]
    public void ToViewModel_WithNoWatchlists_GivesAnEmptyList()
    {
        // Act: signed in, with no watchlists yet. Empty, not null, so the page offers to create one.
        var header = MapWith().Header;

        // Assert
        header.Watchlists.Should().NotBeNull().And.BeEmpty();
        header.InWatchlistsText.Should().BeNull();
    }

    [Fact]
    public void ToViewModel_WithWatchlists_MapsEachInTheGivenOrder()
    {
        // Arrange: not A to Z, so sorting in the mapper would show; the query owns the order
        var tech = new WatchlistMembership(Guid.NewGuid(), "Tech", ContainsStock: true);
        var dividends = new WatchlistMembership(Guid.NewGuid(), "Dividend picks", ContainsStock: false);

        // Act
        var watchlists = MapWith(tech, dividends).Header.Watchlists;

        // Assert
        watchlists.Should().NotBeNull();
        watchlists!.Select(w => (w.Id, w.Name, w.ContainsStock)).Should().Equal(
            (tech.Id, "Tech", true),
            (dividends.Id, "Dividend picks", false));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "In 1 watchlist")]
    [InlineData(2, "In 2 watchlists")]
    [InlineData(3, "In 3 watchlists")]
    public void ToViewModel_InWatchlistsText_CountsTheWatchlistsThatHoldTheStock(int holding, string? expected)
    {
        // Arrange: plus one watchlist without the stock, which mustn't be counted
        var watchlists = Enumerable.Range(1, holding)
            .Select(i => new WatchlistMembership(Guid.NewGuid(), $"Holds it {i}", ContainsStock: true))
            .Append(new WatchlistMembership(Guid.NewGuid(), "Doesn't hold it", ContainsStock: false))
            .ToArray();

        // Act
        var header = MapWith(watchlists).Header;

        // Assert
        header.InWatchlistsText.Should().Be(expected);
    }

    #endregion

    [Fact]
    public void ToViewModel_WhenResultIsNull_Throws()
    {
        // Act
        var act = () => StockDetailsMapper.ToViewModel(null!, null);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    #region Helpers

    // Null watchlists: nothing was read, as for a visitor who isn't signed in
    private static StockDetailsViewModel Map(StockDetailsResult result) => StockDetailsMapper.ToViewModel(result, null);

    private static StockDetailsViewModel MapWith(params WatchlistMembership[] watchlists) =>
        StockDetailsMapper.ToViewModel(Result(), watchlists);

    private static StockAboutViewModel AboutFor(CompanyProfileResult profile) => Map(Result(profile: Loaded(profile))).About;

    #endregion
}
