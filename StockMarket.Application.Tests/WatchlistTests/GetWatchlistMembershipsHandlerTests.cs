using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Watchlists.GetWatchlistMemberships;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.WatchlistTests;

/// <summary>
/// The stock page's watchlist read over a mocked query port: who may read, whose watchlists are read, and that the
/// query's answer comes back as it was given.
/// </summary>
public sealed class GetWatchlistMembershipsHandlerTests
{
    private static readonly StockReference Apple = new(new TickerSymbol("AAPL"), new ExchangeCode("XNAS"));

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IWatchlistQueries> _queriesMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly GetWatchlistMembershipsHandler _sut;

    public GetWatchlistMembershipsHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _sut = new GetWatchlistMembershipsHandler(_queriesMock.Object, _currentUserMock.Object);
    }

    #region Guards

    [Fact]
    public async Task HandleAsync_WhenQueryIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(null!);

        // Assert
        await act.Should().ThrowExactlyAsync<ArgumentNullException>().WithParameterName("query");
        VerifyNoRead();
    }

    [Fact]
    public async Task HandleAsync_WhenStockIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(new GetWatchlistMembershipsQuery(null!));

        // Assert
        await act.Should().ThrowExactlyAsync<ArgumentNullException>().WithParameterName("Stock");
        VerifyNoRead();
    }

    [Fact]
    public async Task HandleAsync_WhenNoUserIsSignedIn_ThrowsWithoutReadingWatchlists()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        // Act
        var act = () => _sut.HandleAsync(new GetWatchlistMembershipsQuery(Apple));

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        VerifyNoRead();
    }

    #endregion

    #region Reading

    [Fact]
    public async Task HandleAsync_ReadsTheSignedInUsersWatchlistsForTheStock()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        Returns();

        // Act
        await _sut.HandleAsync(new GetWatchlistMembershipsQuery(Apple), cts.Token);

        // Assert: whose watchlists comes from ICurrentUserService; the query has no user id to trust
        _queriesMock.Verify(x => x.GetMembershipsAsync(_userId, Apple, cts.Token), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_ReturnsTheWatchlistsInTheQuerysOrder()
    {
        // Arrange: not A to Z, so sorting here would show; the query owns the order
        var tech = new WatchlistMembership(Guid.NewGuid(), "Tech", ContainsStock: true);
        var dividends = new WatchlistMembership(Guid.NewGuid(), "Dividend picks", ContainsStock: false);
        Returns(tech, dividends);

        // Act
        var result = await _sut.HandleAsync(new GetWatchlistMembershipsQuery(Apple));

        // Assert
        result.Should().Equal(tech, dividends);
    }

    [Fact]
    public async Task HandleAsync_WhenTheUserHasNoWatchlists_ReturnsAnEmptyList()
    {
        // Arrange
        Returns();

        // Act
        var result = await _sut.HandleAsync(new GetWatchlistMembershipsQuery(Apple));

        // Assert
        result.Should().NotBeNull().And.BeEmpty();
    }

    #endregion

    #region Helpers

    private void Returns(params WatchlistMembership[] memberships) =>
        _queriesMock
            .Setup(x => x.GetMembershipsAsync(_userId, It.IsAny<StockReference>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(memberships);

    private void VerifyNoRead() =>
        _queriesMock.Verify(
            x => x.GetMembershipsAsync(It.IsAny<Guid>(), It.IsAny<StockReference>(), It.IsAny<CancellationToken>()),
            Times.Never);

    #endregion
}
