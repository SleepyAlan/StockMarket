using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using StockMarket.Application.Abstractions.Identity;
using StockMarket.Application.Abstractions.Persistence;
using StockMarket.Application.Common.Models.Portfolios;
using StockMarket.Application.Features.Portfolios.CreatePortfolio;
using StockMarket.Application.Features.Portfolios.GetPortfolioDetails;
using StockMarket.Application.Features.Portfolios.GetPortfolios;
using StockMarket.Domain.Entities;
using StockMarket.Domain.ValueObjects;
using StockMarket.Web.Controllers;
using StockMarket.Web.Extensions;
using StockMarket.Web.Models.Alerts;
using StockMarket.Web.Models.Portfolios;
using StockMarket.Web.Tests.Helpers;

namespace StockMarket.Web.Tests.Controller;

public sealed class PortfoliosControllerTests
{
    private const string NameTaken = "You already have a portfolio with this name.";
    private const string RetirementCreated = "Portfolio “Retirement” created."; // U+201C and U+201D, as for watchlists

    // 18:30 UTC on Dec 10 is 1:30 PM in New York, so the list says "Dec 10, 2026"
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IPortfolioQueries> _queriesMock = new();
    private readonly Mock<IPortfolioRepository> _repositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly PortfoliosController _sut;

    public PortfoliosControllerTests()
    {
        _currentUserMock.Setup(x => x.UserId).Returns(_userId);
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PortfolioSummary>());

        // The real handlers over mocked ports, so the controller is tested with what it actually calls.
        var getPortfolios = new GetPortfoliosHandler(_queriesMock.Object, _currentUserMock.Object);
        var createPortfolio = new CreatePortfolioHandler(
            _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object, new FixedTimeProvider(Now));
        var getPortfolioDetails = new GetPortfolioDetailsHandler(_queriesMock.Object, _currentUserMock.Object);

        _sut = new PortfoliosController(getPortfolios, createPortfolio, getPortfolioDetails)
        {
            // Alerts go into TempData; the provider only matters when a real request saves them.
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
    }

    #region Attributes

    [Fact]
    public void Controller_RequiresASignedInUser()
    {
        // Assert: on the class, so no action can be left open by mistake
        typeof(PortfoliosController).Should().BeDecoratedWith<AuthorizeAttribute>();
    }

    [Fact]
    public void Controller_IsRoutedAtLowercasePortfolios()
    {
        // Assert
        typeof(PortfoliosController).Should()
            .BeDecoratedWith<RouteAttribute>(attribute => attribute.Template == "portfolios");
    }

    [Fact]
    public void Index_IsAGetOfTheControllersOwnUrl()
    {
        // Assert: no template of its own, so the page is /portfolios
        typeof(PortfoliosController).GetMethod(nameof(PortfoliosController.Index))!
            .Should().BeDecoratedWith<HttpGetAttribute>(attribute => string.IsNullOrEmpty(attribute.Template));
    }

    [Fact]
    public void Create_IsAPostToTheControllersOwnUrl()
    {
        // Assert: the form posts back to the page it's on
        typeof(PortfoliosController).GetMethod(nameof(PortfoliosController.Create))!
            .Should().BeDecoratedWith<HttpPostAttribute>(attribute => string.IsNullOrEmpty(attribute.Template));
    }

    [Fact]
    public void Details_IsAGetOfAGuidId()
    {
        // Assert: without the constraint a malformed id still gets a 404 (it binds as Guid.Empty and finds nothing),
        // so this is the test that notices the constraint is gone
        typeof(PortfoliosController).GetMethod(nameof(PortfoliosController.Details))!
            .Should().BeDecoratedWith<HttpGetAttribute>(attribute => attribute.Template == "{id:guid}");
    }

    #endregion

    #region Index

    [Fact]
    public async Task Index_ShowsTheUsersPortfoliosAndAnEmptyForm()
    {
        // Arrange
        ArrangePortfolios(new PortfolioSummary(Guid.NewGuid(), "Retirement", Now));

        // Act
        var result = await _sut.Index(CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: false);
        model.Portfolios.Select(row => (row.Name, row.CreatedOn)).Should().Equal(("Retirement", "Dec 10, 2026"));
        model.NewPortfolio.Name.Should().BeEmpty();
    }

    [Fact]
    public async Task Index_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.Index(cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetByUserIdAsync(_userId, cts.Token), Times.Once);
    }

    #endregion

    #region Create

    [Fact]
    public async Task Create_WhenInputIsInvalid_ShowsTheListAgainWithoutCreating()
    {
        // Arrange: model binding has already recorded the field's error
        var input = new CreatePortfolioInput { Name = "" };
        _sut.ModelState.AddModelError(nameof(CreatePortfolioInput.Name), "Enter a name for the portfolio.");
        ArrangePortfolios(new PortfolioSummary(Guid.NewGuid(), "Retirement", Now));

        // Act
        var result = await _sut.Create(input, CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: true);
        model.NewPortfolio.Should().BeSameAs(input);
        model.Portfolios.Should().ContainSingle().Which.Name.Should().Be("Retirement");
        _repositoryMock.Verify(
            x => x.PortfolioExistsByNameAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task Create_WhenNameIsTaken_ShowsFieldErrorAndTheListAgain()
    {
        // Arrange
        var input = new CreatePortfolioInput { Name = "Retirement" };
        _repositoryMock
            .Setup(x => x.PortfolioExistsByNameAsync(_userId, "Retirement", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _sut.Create(input, CancellationToken.None);

        // Assert
        var model = UnwrapIndexView(result, requireViewName: true);
        model.NewPortfolio.Should().BeSameAs(input);
        _sut.ModelState[nameof(CreatePortfolioInput.Name)]!.Errors
            .Select(error => error.ErrorMessage).Should().Equal(NameTaken);
        _queriesMock.Verify(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()), Times.Once);
        VerifyNothingSaved();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithNewName_SavesAUsdPortfolioForTheCurrentUser()
    {
        // Act
        await _sut.Create(new CreatePortfolioInput { Name = "Retirement" }, CancellationToken.None);

        // Assert
        _repositoryMock.Verify(
            x => x.AddAsync(
                It.Is<Portfolio>(portfolio =>
                    portfolio.UserId == _userId &&
                    portfolio.Name == "Retirement" &&
                    portfolio.Currency.Value == "USD" &&
                    portfolio.CreatedAtUtc == Now),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_WithNewName_RedirectsToTheListWithASuccessAlert()
    {
        // Act
        var result = await _sut.Create(new CreatePortfolioInput { Name = "Retirement" }, CancellationToken.None);

        // Assert: post/redirect/get, so refreshing the list can't post again
        var redirect = result.Should().BeOfType<RedirectToActionResult>().Subject;
        redirect.ActionName.Should().Be(nameof(PortfoliosController.Index));
        (redirect.ControllerName ?? "Portfolios").Should().Be("Portfolios"); // null means this controller
        _sut.TempData.TakeAlerts().Should().Equal(new AlertMessage(AlertLevel.Success, RetirementCreated));
    }

    [Fact]
    public async Task Create_PassesCancellationTokenToTheHandler()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        // Act
        await _sut.Create(new CreatePortfolioInput { Name = "Retirement" }, cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.PortfolioExistsByNameAsync(_userId, "Retirement", cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task Create_WhenTheRepositoryThrowsInvalidOperationException_LetsItPropagate()
    {
        // Arrange: only DuplicatePortfolioNameException means "name taken"; this is what an EF Core misuse looks like
        _repositoryMock
            .Setup(x => x.PortfolioExistsByNameAsync(_userId, "Retirement", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("A second operation was started on this context instance."));

        // Act
        var act = () => _sut.Create(new CreatePortfolioInput { Name = "Retirement" }, CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    #endregion

    #region Details

    [Fact]
    public async Task Details_ForTheUsersPortfolio_ShowsIt()
    {
        // Arrange
        var portfolioId = Guid.NewGuid();
        _queriesMock
            .Setup(x => x.GetDetailsAsync(_userId, portfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PortfolioDetails(portfolioId, "Retirement", new CurrencyCode("USD"), Now));

        // Act
        var result = await _sut.Details(portfolioId, CancellationToken.None);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        (view.ViewName ?? "Details").Should().Be("Details"); // null means the action's own name
        view.StatusCode.Should().BeNull(); // 200
        var model = view.Model.Should().BeOfType<PortfolioDetailsViewModel>().Subject;
        model.Should().BeEquivalentTo(new { Name = "Retirement", CreatedOn = "Dec 10, 2026", Currency = "USD" });
    }

    [Fact]
    public async Task Details_WhenTheQueryFindsNothing_ReturnsNotFound()
    {
        // Arrange: an unknown id and someone else's portfolio both come back null, the mock's default

        // Act
        var result = await _sut.Details(Guid.NewGuid(), CancellationToken.None);

        // Assert: an empty 404, which the status-code page turns into "Page not found"
        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Details_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var portfolioId = Guid.NewGuid();

        // Act
        await _sut.Details(portfolioId, cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetDetailsAsync(_userId, portfolioId, cts.Token), Times.Once);
    }

    #endregion

    #region Helpers

    private void ArrangePortfolios(params PortfolioSummary[] portfolios) =>
        _queriesMock
            .Setup(x => x.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(portfolios);

    /// <summary>
    /// The Index view with a 200 and its model. A failed POST must name the view, or MVC looks for Create.cshtml;
    /// the Index action itself may leave the name to MVC.
    /// </summary>
    private static PortfolioIndexViewModel UnwrapIndexView(IActionResult result, bool requireViewName)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        if (requireViewName)
        {
            view.ViewName.Should().Be("Index");
        }
        else
        {
            (view.ViewName ?? "Index").Should().Be("Index"); // null means the action's own name
        }

        view.StatusCode.Should().BeNull(); // 200
        return view.Model.Should().BeOfType<PortfolioIndexViewModel>().Subject;
    }

    private void VerifyNothingSaved()
    {
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
