using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Application.Features.Portfolios.GetPortfolios;

namespace StockMarket.Application.Tests.PortfolioTests;

public sealed class GetPortfoliosHandlerTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IPortfolioQueries> _queriesMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly GetPortfoliosHandler _sut;

    public GetPortfoliosHandlerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PortfolioSummary>());

        _sut = new GetPortfoliosHandler(_queriesMock.Object, _currentUserMock.Object);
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
        var act = () => _sut.HandleAsync(new GetPortfoliosQuery(), CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated.");
        _queriesMock.Verify(
            x => x.GetByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleAsync_ReturnsTheCurrentUsersPortfoliosInTheQuerysOrder()
    {
        // Arrange: deliberately not A to Z; the query sorts, and the handler keeps its order
        var summaries = new[]
        {
            new PortfolioSummary(Guid.NewGuid(), "Retirement", Created),
            new PortfolioSummary(Guid.NewGuid(), "Brokerage", Created.AddDays(-12))
        };
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(summaries);

        // Act
        var result = await _sut.HandleAsync(new GetPortfoliosQuery(), CancellationToken.None);

        // Assert
        result.Should().Equal(summaries);
    }

    [Fact]
    public async Task HandleAsync_PassesTheCurrentUserAndCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.HandleAsync(new GetPortfoliosQuery(), cts.Token);

        // Assert: the user comes from the signed-in identity, never from the request
        _queriesMock.Verify(x => x.GetByUserIdAsync(_userId, cts.Token), Times.Once);
    }
}
