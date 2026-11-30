using FluentAssertions;
using StockMarket.Application.Common.Models;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Tests.Mapping;

public sealed class ExchangeNamesTests
{
    [Fact]
    public void EverySupportedExchange_HasADisplayName()
    {
        // Guards future additions to SupportedExchanges.
        // UI would otherwise fall back to showing a raw MIC.
        foreach (var exchange in SupportedExchanges.All)
        {
            ExchangeNames.For(exchange).Should()
                .NotBe(exchange.Value, $"{exchange.Value} needs a display name");
        }
    }

    [Fact]
    public void For_WhenMicIsUnknown_FallsBackToTheMic()
    {
        ExchangeNames.For("XTSE").Should().Be("XTSE");
    }

    [Fact]
    public void SupportedList_ReadsAsASentence()
    {
        ExchangeNames.SupportedList.Should().Be("Nasdaq, NYSE, NYSE Arca, Cboe BZX and NYSE American");
    }
}
