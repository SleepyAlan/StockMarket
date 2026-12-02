using FluentAssertions;
using StockMarket.Web.Mapping;

namespace StockMarket.Web.Tests.Mapping;

public sealed class StockRouteTests
{
    [Theory]
    [InlineData("XNAS", "AAPL", "XNAS", "AAPL")]
    [InlineData("xnas", "aapl", "XNAS", "AAPL")]
    [InlineData("XNYS", "brk.b", "XNYS", "BRK.B")]
    public void TryParse_WhenValuesAreWellFormed_ReturnsTheNormalizedListing(
        string mic, string symbol, string expectedMic, string expectedSymbol)
    {
        // Act
        var parsed = StockRoute.TryParse(mic, symbol, out var stock);

        // Assert
        parsed.Should().BeTrue();
        stock.Should().NotBeNull();
        stock!.Exchange.Value.Should().Be(expectedMic);
        stock.Symbol.Value.Should().Be(expectedSymbol);
    }

    [Fact]
    public void TryParse_DoesNotCheckWhetherTheExchangeIsSupported()
    {
        // Act: support is the handler's decision; this only checks the shape
        var parsed = StockRoute.TryParse("XLON", "VOD", out var stock);

        // Assert
        parsed.Should().BeTrue();
        stock!.Exchange.Value.Should().Be("XLON");
    }

    [Theory]
    [InlineData("XNAS", "A!B")]                   // a character the Domain rejects
    [InlineData("XNAS", "ABCDEFGHIJKLMNOPQRSTU")] // 21 characters, one over the limit
    [InlineData("XNAS", ".AAPL")]                 // must start with a letter or digit
    [InlineData("XN-S", "AAPL")]                  // MICs are letters and digits only
    [InlineData("XNAS", "")]
    [InlineData("XNAS", "   ")]
    [InlineData(null, "AAPL")]
    [InlineData("XNAS", null)]
    public void TryParse_WhenValuesCannotBeAListing_ReturnsFalse(string? mic, string? symbol)
    {
        // Act
        var parsed = StockRoute.TryParse(mic, symbol, out var stock);

        // Assert
        parsed.Should().BeFalse();
        stock.Should().BeNull();
    }
}
