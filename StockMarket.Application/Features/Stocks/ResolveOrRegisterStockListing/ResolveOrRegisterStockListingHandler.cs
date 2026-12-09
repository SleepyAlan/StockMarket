using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Abstractions.StockMarketData;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Common.Models;
using StockMarket.Domain.Entities;

namespace StockMarket.Application.Features.Stocks.ResolveOrRegisterStockListing;

/// <summary>
/// Finds the listing for a stock, registering it with its company first if nobody has added it before. Listings are
/// shared by every user, and they're created only here, from what the providers have verified.
/// </summary>
public sealed class ResolveOrRegisterStockListingHandler
{
    private readonly IStockCatalogRepository _repository;
    private readonly IStockListingMetadataProvider _stockListingProvider;
    private readonly ICompanyProfileProvider _companyProfileProvider;
    private readonly IUnitOfWork _unitOfWork;

    public ResolveOrRegisterStockListingHandler(
        IStockCatalogRepository repository,
        IStockListingMetadataProvider stockListingProvider,
        ICompanyProfileProvider companyProfileProvider,
        IUnitOfWork unitOfWork)
    {
        _repository = repository;
        _stockListingProvider = stockListingProvider;
        _companyProfileProvider = companyProfileProvider;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Returns the stored listing's id. Otherwise checks the stock against the catalogue and registers it with its
    /// company in one save, taking the company's details from its profile when the provider has one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A stock without a profile, as most ETFs are, is still registered. Its company takes the catalogue's name for
    /// it, or its symbol when the catalogue has none, and its country stays unknown rather than being guessed from the
    /// exchange. A profile that can't be loaded stops registration instead, because nothing updates a stored company
    /// later.
    /// </para>
    /// <para>
    /// A stored listing never calls the providers, so it can still be added while market data is down. Registration
    /// saves on its own: if the caller's next step fails, the listing stays registered, which is harmless because
    /// listings are shared.
    /// </para>
    /// </remarks>
    /// <returns>The listing's id.</returns>
    /// <exception cref="StockListingNotFoundException">
    /// The exchange isn't supported, or the catalogue doesn't list the symbol on it. Nothing is registered.
    /// </exception>
    /// <exception cref="MarketDataUnavailableException">
    /// A provider couldn't be reached to verify a new stock or to load its profile. Nothing is registered.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A provider described a different stock from the one asked for, which is a provider bug. Nothing is registered.
    /// </exception>
    public async Task<Guid> HandleAsync(
        ResolveOrRegisterStockListingCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        StockReference stock = command.Stock;
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(stock.Symbol);
        ArgumentNullException.ThrowIfNull(stock.Exchange);


        if (!SupportedExchanges.IsSupported(stock.Exchange))
        {
            throw new StockListingNotFoundException(stock);
        }

        var existingId = await _repository
            .GetListingIdAsync(stock, cancellationToken);

        if (existingId.HasValue)
        {
            return existingId.Value;
        }

        // Resolve the stock listing via the external provider.
        var verified = await _stockListingProvider
            .ResolveAsync(stock, cancellationToken)
            ?? throw new StockListingNotFoundException(stock);

        if (verified.Stock != stock)
        {
            throw new InvalidOperationException(
                "The provider returned a different stock listing.");
        }


        var profile = await _companyProfileProvider
            .GetCompanyProfileAsync(stock, cancellationToken);

        if (profile is not null && profile.Stock != stock)
        {
            throw new InvalidOperationException(
                "The profile provider returned a different stock listing.");
        }
        string companyName;
        if (!string.IsNullOrWhiteSpace(profile?.Name)) companyName = profile.Name;
        else if (!string.IsNullOrWhiteSpace(verified.Name)) companyName = verified.Name;
        else companyName = stock.Symbol.Value;

        // Reduces concurrent inserts, but does not eliminate the possibility
        // of a race condition. Ensure in repository/database enforces uniqueness.
        existingId = await _repository
            .GetListingIdAsync(stock, cancellationToken);

        if (existingId.HasValue)
        { 
            return existingId.Value;
        }

        var company = new Company(companyName, profile?.CountryCode);

        company.UpdateCompanyProfile(
            companyName,
            profile?.Sector,
            profile?.Industry,
            profile?.Description,
            profile?.WebsiteUrl);

        var listing = new StockListing(
            company.CompanyId,
            stock.Symbol,
            stock.Exchange,
            verified.Currency);

        // Initiate the registration of both entities to the repository.
        await _repository.AddCompanyAsync(company, cancellationToken);
        await _repository.AddStockListingAsync(listing, cancellationToken);
        // Persist both entities atomically.
        await _unitOfWork.SaveChangesAsync(cancellationToken);


        return listing.StockListingId;
    }
}
