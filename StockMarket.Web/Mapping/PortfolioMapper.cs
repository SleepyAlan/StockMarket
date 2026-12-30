using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Models.Portfolios;
using StockMarket.Web.Presentation;

namespace StockMarket.Web.Mapping;

/// <summary>Turns portfolio read models into the view models the portfolio pages render.</summary>
public static class PortfolioMapper
{
    /// <summary>
    /// The list page's model. Keeps the portfolios in the order given (the query sorts them), shows each creation
    /// date as a New York date like every other date in the app, and carries the form's input through, so a failed
    /// create shows what was typed.
    /// </summary>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static PortfolioIndexViewModel ToIndexViewModel(
        IReadOnlyList<PortfolioSummary> portfolios, CreatePortfolioInput newPortfolio)
    {
        ArgumentNullException.ThrowIfNull(portfolios);
        ArgumentNullException.ThrowIfNull(newPortfolio);

        return new PortfolioIndexViewModel
        {
            Portfolios = portfolios.Select(p => new PortfolioSummaryViewModel
            {
                Id = p.Id,
                Name = p.Name,
                CreatedOn = MarketFormat.EasternDate(p.CreatedAtUtc)
            }).ToList(),
            NewPortfolio = newPortfolio
        };
    }

    /// <summary>
    /// A portfolio page's model: the creation date as a New York date, like every other date in the app, the currency
    /// as its code, and one row per transaction in the order given (the query sorts them), with its amount in the
    /// portfolio's currency.
    /// </summary>
    /// <remarks>
    /// A transaction's date is already a New York calendar date, so it's only formatted. The creation time is an
    /// instant, so it's converted first.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="details"/> is null.</exception>
    public static PortfolioDetailsViewModel ToDetailsViewModel(PortfolioDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        return new PortfolioDetailsViewModel
        {
            Id = details.Id,
            Name = details.Name,
            CreatedOn = MarketFormat.EasternDate(details.CreatedAtUtc),
            Currency = details.Currency.Value,
            Transactions = details.Transactions.Select(t => new PortfolioTransactionViewModel
            {
                Date = MarketFormat.Date(t.Date),
                Type = t.Type.ToString(),
                Amount = MarketFormat.Amount(new Money(t.Amount, details.Currency))
            }).ToList()
        };
    }

    /// <summary>
    /// The deposit page's model: the portfolio's id, name and currency code, the dates the picker allows (from
    /// <see cref="PortfolioTransaction.EarliestDate"/> to <paramref name="today"/>), and the form's input, passed
    /// through as is.
    /// </summary>
    /// <remarks>
    /// <paramref name="today"/> is today in New York, worked out by the caller, so the mapper never reads a clock.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="details"/> or <paramref name="deposit"/> is null.
    /// </exception>
    public static RecordDepositViewModel ToDepositViewModel(
        PortfolioDetails details,
        RecordDepositInput deposit,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(deposit);

        return new RecordDepositViewModel
        {
            PortfolioId = details.Id,
            PortfolioName = details.Name,
            Currency = details.Currency.Value,
            EarliestDate = PortfolioTransaction.EarliestDate,
            LatestDate = today,
            Deposit = deposit
        };
    }
}
