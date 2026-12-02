using StockMarket.Application.Common.Models;
using StockMarket.Domain.ValueObjects;
using System.Diagnostics.CodeAnalysis;

namespace StockMarket.Web.Mapping;

public static class StockRoute
{
    /// <summary>
    /// Converts the specified exchange code and ticker symbol to a <see cref="StockReference"/>.
    /// </summary>
    /// <param name="mic">The market identifier code (MIC) of the exchange.</param>
    /// <param name="symbol">The ticker symbol of the stock.</param>
    /// <param name="stock">When this method returns <see langword="true"/>, contains the parsed <see cref="StockReference"/>; otherwise,
    /// <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the values were parsed successfully; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(string? mic, string? symbol, [NotNullWhen(true)] out StockReference? stock)
    {
        try
        {
            // Validate the inputs, fine if null as constructor will throw if invalid
            var reference = new StockReference(new TickerSymbol(symbol!), new ExchangeCode(mic!));
            stock = reference;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentNullException)
        {
            stock = null;
            return false;
        }
    }
}
