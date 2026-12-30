using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Application.Features.Portfolios.GetPortfolioDetails;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.PortfolioTests;

public sealed class GetPortfolioDetailsHandlerTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _portfolioId = Guid.NewGuid();
    private readonly Mock<IPortfolioQueries> _queriesMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly GetPortfolioDetailsHandler _sut;

    public GetPortfolioDetailsHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _queriesMock
            .Setup(x => x.GetDetailsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PortfolioDetails?)null);

        _sut = new GetPortfolioDetailsHandler(_queriesMock.Object, _currentUserMock.Object);
    }

    [Fact]
    public async Task HandleAsync_WhenQueryIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(null!, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("query");
    }

    [Fact]
    public async Task HandleAsync_WhenNoUserIsSignedIn_ThrowsUnauthorizedAccessExceptionWithoutQuerying()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        // Act
        var act = () => _sut.HandleAsync(new GetPortfolioDetailsQuery(_portfolioId), CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated.");
        _queriesMock.Verify(
            x => x.GetDetailsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task HandleAsync_AsksForTheCurrentUsersPortfolioAndReturnsIt()
    {
        // Arrange: the mock answers only for (current user, requested portfolio), so swapped ids would get null
        var details = new PortfolioDetails(_portfolioId, "Retirement", new CurrencyCode("USD"), Created, []);
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, _portfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(details);

        // Act
        var result = await _sut.HandleAsync(new GetPortfolioDetailsQuery(_portfolioId), CancellationToken.None);

        // Assert
        result.Should().BeSameAs(details);
    }

    [Fact]
    public async Task HandleAsync_WhenTheUserHasNoSuchPortfolio_ReturnsNull()
    {
        // Arrange: a missing portfolio and someone else's look the same from here, and neither is an error
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, _portfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PortfolioDetails?)null);

        // Act
        var result = await _sut.HandleAsync(new GetPortfolioDetailsQuery(_portfolioId), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task HandleAsync_PassesTheCurrentUserAndCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.HandleAsync(new GetPortfolioDetailsQuery(_portfolioId), cts.Token);

        // Assert: the user comes from the signed-in identity, never from the request
        _queriesMock.Verify(x => x.GetDetailsAsync(_userId, _portfolioId, cts.Token), Times.Once);
    }
}
