using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Watchlists;
using StockMarket.Application.Features.Watchlists.GetWatchlistDetails;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.WatchlistTests;

public sealed class GetWatchlistDetailsHandlerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _watchlistId = Guid.NewGuid();
    private readonly Mock<IWatchlistQueries> _queriesMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly GetWatchlistDetailsHandler _sut;

    public GetWatchlistDetailsHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _sut = new GetWatchlistDetailsHandler(_queriesMock.Object, _currentUserMock.Object);
    }

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenQueryIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(null!, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("query");
    }

    [Fact]
    public async Task HandleAsync_WhenUserIsNotAuthenticated_ThrowsWithoutQuerying()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        // Act
        var act = () => _sut.HandleAsync(new GetWatchlistDetailsQuery(_watchlistId), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedAccessException>().WithMessage("User must be authenticated.");
        _queriesMock.Verify(
            x => x.GetDetailsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleAsync_AsksForTheCurrentUsersWatchlistAndReturnsIt()
    {
        // Arrange: the mock answers only for (current user, requested watchlist), so swapped ids would get null
        var details = new WatchlistDetails(_watchlistId, "Tech",
        [
            new WatchlistStock(Guid.NewGuid(), new TickerSymbol("MSFT"), new ExchangeCode("XNAS"),
                "Microsoft Corporation", DateTimeOffset.UtcNow)
        ]);
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, _watchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(details);

        // Act
        var result = await _sut.HandleAsync(new GetWatchlistDetailsQuery(_watchlistId), CancellationToken.None);

        // Assert
        result.Should().BeSameAs(details);
    }

    [Fact]
    public async Task HandleAsync_WhenTheUserHasNoSuchWatchlist_ReturnsNull()
    {
        // Arrange: a missing watchlist and someone else's look the same from here
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, _watchlistId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((WatchlistDetails?)null);

        // Act
        var result = await _sut.HandleAsync(new GetWatchlistDetailsQuery(_watchlistId), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task HandleAsync_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.HandleAsync(new GetWatchlistDetailsQuery(_watchlistId), cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetDetailsAsync(_userId, _watchlistId, cts.Token), Times.Once);
    }

    #endregion
}
