using FluentAssertions;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Exceptions;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Tests.Helpers;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;

namespace StockMarket.Application.Tests.PortfolioTests;

public sealed class CreatePortfolioHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IPortfolioRepository> _repositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly List<Portfolio> _added = [];
    private readonly CreatePortfolioHandler _sut;

    public CreatePortfolioHandlerTests()
    {
        // A signed-in user, a free name, and a record of what the handler adds
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _repositoryMock
            .Setup(x => x.PortfolioExistsByNameAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repositoryMock
            .Setup(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()))
            .Callback<Portfolio, CancellationToken>((portfolio, _) => _added.Add(portfolio))
            .Returns(Task.CompletedTask);
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _sut = new CreatePortfolioHandler(
            _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object, new FixedTimeProvider(Now));
    }

    #region Guards

    [Fact]
    public async Task HandleAsync_WhenCommandIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => _sut.HandleAsync(null!, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("command");
    }

    [Fact]
    public async Task HandleAsync_WhenNoUserIsSignedIn_ThrowsUnauthorizedAccessExceptionAndTouchesNothing()
    {
        // Arrange
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        // Act
        var act = () => _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated.");
        VerifyNameNeverChecked();
        VerifyNothingSaved();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandleAsync_WhenNameIsBlank_ThrowsBeforeAskingTheRepository(string name)
    {
        // Act
        var act = () => _sut.HandleAsync(new CreatePortfolioCommand(name), CancellationToken.None);

        // Assert: the entity checks the name first, so an invalid one never reaches the database
        await act.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        VerifyNameNeverChecked();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WhenNameIsTooLong_ThrowsBeforeAskingTheRepository()
    {
        // Arrange
        var command = new CreatePortfolioCommand(new string('a', Portfolio.NameMaxLength + 1));

        // Act
        var act = () => _sut.HandleAsync(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        VerifyNameNeverChecked();
        VerifyNothingSaved();
    }

    #endregion

    #region Duplicate names

    [Fact]
    public async Task HandleAsync_WhenNameIsTaken_ThrowsDuplicatePortfolioNameExceptionAndSavesNothing()
    {
        // Arrange
        ArrangeNameTaken("Retirement");

        // Act
        var act = () => _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert
        (await act.Should().ThrowExactlyAsync<DuplicatePortfolioNameException>())
            .Which.Name.Should().Be("Retirement");
        VerifyNothingSaved();
    }

    [Fact]
    public async Task HandleAsync_WithSurroundingSpaces_ChecksTheTrimmedNameForTheCurrentUser()
    {
        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("  Retirement  "), CancellationToken.None);

        // Assert: "Retirement" is what the entity stores, so that's the name to look for
        _repositoryMock.Verify(
            x => x.PortfolioExistsByNameAsync(_userId, "Retirement", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenPaddedNameIsTaken_ThrowsWithTheTrimmedName()
    {
        // Arrange: checking the untrimmed name would miss this, and the unique index would fail at save
        ArrangeNameTaken("Retirement");

        // Act
        var act = () => _sut.HandleAsync(new CreatePortfolioCommand("  Retirement"), CancellationToken.None);

        // Assert
        (await act.Should().ThrowExactlyAsync<DuplicatePortfolioNameException>())
            .Which.Name.Should().Be("Retirement");
        VerifyNothingSaved();
    }

    #endregion

    #region Creating

    [Fact]
    public async Task HandleAsync_WithNewName_AddsAPortfolioOwnedByTheCurrentUser()
    {
        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("  Retirement  "), CancellationToken.None);

        // Assert
        var portfolio = _added.Should().ContainSingle().Subject;
        portfolio.UserId.Should().Be(_userId);
        portfolio.Name.Should().Be("Retirement");
    }

    [Fact]
    public async Task HandleAsync_WithNewName_CreatesThePortfolioInUsDollars()
    {
        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert: every supported exchange trades in US dollars, so every portfolio is in USD for now
        _added.Should().ContainSingle().Which.Currency.Should().Be(new CurrencyCode("USD"));
    }

    [Fact]
    public async Task HandleAsync_WithNewName_TakesCreatedAtFromTheTimeProvider()
    {
        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert: the fixed clock's time, which DateTimeOffset.UtcNow would never give
        _added.Should().ContainSingle().Which.CreatedAtUtc.Should().Be(Now);
    }

    [Fact]
    public async Task HandleAsync_WithNewName_AddsThenSavesOnce()
    {
        // Arrange
        var calls = new List<string>();
        _repositoryMock
            .Setup(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("add"))
            .Returns(Task.CompletedTask);
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("save"))
            .ReturnsAsync(1);

        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert
        calls.Should().Equal("add", "save");
    }

    [Fact]
    public async Task HandleAsync_WithNewName_ReturnsTheNewPortfoliosId()
    {
        // Act
        var id = await _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert
        id.Should().NotBe(Guid.Empty);
        id.Should().Be(_added.Should().ContainSingle().Subject.PortfolioId);
    }

    [Fact]
    public async Task HandleAsync_PassesTheCancellationTokenToEveryCall()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.PortfolioExistsByNameAsync(_userId, "Retirement", cts.Token), Times.Once);
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<Portfolio>(), cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_WhenSavingFails_LetsTheExceptionPropagate()
    {
        // Arrange: whatever the save throws, the handler doesn't catch it
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Save failed."));

        // Act
        var act = () => _sut.HandleAsync(new CreatePortfolioCommand("Retirement"), CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    #endregion

    #region Helpers

    private void ArrangeNameTaken(string name) =>
        _repositoryMock
            .Setup(x => x.PortfolioExistsByNameAsync(_userId, name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

    private void VerifyNameNeverChecked() =>
        _repositoryMock.Verify(
            x => x.PortfolioExistsByNameAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);

    private void VerifyNothingSaved()
    {
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
