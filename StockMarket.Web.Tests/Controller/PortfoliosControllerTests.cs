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
using StockMarket.Application.Features.Portfolios.RecordDeposit;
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
    private const string AmountKey = "Deposit.Amount"; // what the form's fields post as, and their ModelState keys
    private const string DateKey = "Deposit.Date";

    // 18:30 UTC on Dec 10 is 1:30 PM in New York, so the list says "Dec 10, 2026" and "today" is Dec 10
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);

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

        _sut = CreateController(Now);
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

    [Fact]
    public void Deposit_IsAGetAndAPostOfTheSameUrl()
    {
        // Assert: one URL for both, so logging in after the session expired comes back to the form, not to a 405
        const string template = "{id:guid}/deposit";
        typeof(PortfoliosController)
            .GetMethod(nameof(PortfoliosController.Deposit), [typeof(Guid), typeof(CancellationToken)])!
            .Should().BeDecoratedWith<HttpGetAttribute>(attribute => attribute.Template == template);
        typeof(PortfoliosController)
            .GetMethod(
                nameof(PortfoliosController.Deposit),
                [typeof(Guid), typeof(RecordDepositInput), typeof(CancellationToken)])!
            .Should().BeDecoratedWith<HttpPostAttribute>(attribute => attribute.Template == template);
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
    public async Task Create_WithNewName_RedirectsToTheNewPortfolioWithASuccessAlert()
    {
        // Arrange: keep the portfolio the handler adds, to compare its id
        Portfolio? added = null;
        _repositoryMock
            .Setup(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()))
            .Callback<Portfolio, CancellationToken>((portfolio, _) => added = portfolio)
            .Returns(Task.CompletedTask);

        // Act
        var result = await _sut.Create(new CreatePortfolioInput { Name = "Retirement" }, CancellationToken.None);

        // Assert: post/redirect/get, so refreshing the page can't post again
        ShouldRedirectToDetails(result, added!.PortfolioId);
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
            .ReturnsAsync(new PortfolioDetails(
                portfolioId, "Retirement", new CurrencyCode("USD"), Now,
                [new PortfolioTransactionSummary(new DateOnly(2026, 12, 1), PortfolioTransactionType.Deposit, 1500m)]));

        // Act
        var result = await _sut.Details(portfolioId, CancellationToken.None);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        (view.ViewName ?? "Details").Should().Be("Details"); // null means the action's own name
        view.StatusCode.Should().BeNull(); // 200
        var model = view.Model.Should().BeOfType<PortfolioDetailsViewModel>().Subject;
        model.Should().BeEquivalentTo(new { Name = "Retirement", CreatedOn = "Dec 10, 2026", Currency = "USD" });
        model.Transactions.Select(row => (row.Date, row.Type, row.Amount))
            .Should().Equal(("Dec 1, 2026", "Deposit", "$1,500.00"));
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

    #region Deposit form

    [Fact]
    public async Task DepositForm_ForTheUsersPortfolio_StartsWithABlankAmountAndToday()
    {
        // Arrange
        var portfolio = ArrangePortfolio();

        // Act
        var result = await _sut.Deposit(portfolio.PortfolioId, CancellationToken.None);

        // Assert
        var model = UnwrapDepositView(result);
        model.PortfolioId.Should().Be(portfolio.PortfolioId);
        model.PortfolioName.Should().Be("Retirement");
        model.Deposit.Amount.Should().BeNull();
        model.Deposit.Date.Should().Be(Today);
        model.LatestDate.Should().Be(Today);
    }

    [Fact]
    public async Task DepositForm_InTheEveningInNewYork_StartsWithNewYorksDate()
    {
        // Arrange: 03:30 UTC on Dec 11 is 10:30 PM on Dec 10 in New York
        var portfolio = ArrangePortfolio();
        var controller = CreateController(new DateTimeOffset(2026, 12, 11, 3, 30, 0, TimeSpan.Zero));

        // Act
        var result = await controller.Deposit(portfolio.PortfolioId, CancellationToken.None);

        // Assert: the UTC date would be a date the domain refuses
        var model = UnwrapDepositView(result);
        model.Deposit.Date.Should().Be(new DateOnly(2026, 12, 10));
        model.LatestDate.Should().Be(new DateOnly(2026, 12, 10));
    }

    [Fact]
    public async Task DepositForm_WhenTheQueryFindsNothing_ReturnsNotFound()
    {
        // Arrange: an unknown id and someone else's portfolio both come back null, the mock's default

        // Act
        var result = await _sut.Deposit(Guid.NewGuid(), CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task DepositForm_PassesCancellationTokenToTheQuery()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var portfolio = ArrangePortfolio();

        // Act
        await _sut.Deposit(portfolio.PortfolioId, cts.Token);

        // Assert
        _queriesMock.Verify(x => x.GetDetailsAsync(_userId, portfolio.PortfolioId, cts.Token), Times.Once);
    }

    #endregion

    #region Deposit

    [Fact]
    public async Task Deposit_WithAValidInput_RecordsItAndSaves()
    {
        // Arrange
        var portfolio = ArrangePortfolio();
        var input = new RecordDepositInput { Amount = 1500.50m, Date = new DateOnly(2026, 12, 1) };

        // Act
        await _sut.Deposit(portfolio.PortfolioId, input, CancellationToken.None);

        // Assert
        portfolio.Transactions.Select(deposit => (deposit.Amount, deposit.Date))
            .Should().Equal((1500.50m, new DateOnly(2026, 12, 1)));
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Deposit_WithAValidInput_RedirectsToThePortfolioWithASuccessAlert()
    {
        // Arrange
        var portfolio = ArrangePortfolio();
        var input = new RecordDepositInput { Amount = 1500m, Date = new DateOnly(2026, 12, 1) };

        // Act
        var result = await _sut.Deposit(portfolio.PortfolioId, input, CancellationToken.None);

        // Assert: the alert repeats the amount and date as the app read them
        ShouldRedirectToDetails(result, portfolio.PortfolioId);
        _sut.TempData.TakeAlerts().Should().Equal(
            new AlertMessage(AlertLevel.Success, "Deposit of $1,500.00 recorded for Dec 1, 2026."));
    }

    [Fact]
    public async Task Deposit_WhenInputIsInvalid_ShowsTheFormAsPostedWithoutRecording()
    {
        // Arrange: model binding has already recorded the field's error
        var portfolio = ArrangePortfolio();
        var input = new RecordDepositInput { Amount = null, Date = new DateOnly(2026, 12, 1) };
        _sut.ModelState.AddModelError(AmountKey, "Enter an amount.");

        // Act
        var result = await _sut.Deposit(portfolio.PortfolioId, input, CancellationToken.None);

        // Assert
        var model = UnwrapDepositView(result);
        model.PortfolioName.Should().Be("Retirement");
        model.Deposit.Should().BeSameAs(input);
        model.LatestDate.Should().Be(Today);
        VerifyNoPortfolioLoaded();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task Deposit_WhenInputIsInvalidAndTheQueryFindsNothing_ReturnsNotFound()
    {
        // Arrange: a bad amount posted to someone else's portfolio mustn't get a form with its name
        _sut.ModelState.AddModelError(AmountKey, "Enter an amount.");

        // Act
        var result = await _sut.Deposit(Guid.NewGuid(), new RecordDepositInput(), CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Deposit_ToAnotherUsersPortfolio_ReturnsNotFoundWithoutRecording()
    {
        // Arrange: the repository finds it, since it doesn't check the owner; the handler does
        var theirs = ArrangePortfolio(ownerId: Guid.NewGuid());
        var input = new RecordDepositInput { Amount = 1500m, Date = Today };

        // Act
        var result = await _sut.Deposit(theirs.PortfolioId, input, CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFoundResult>();
        theirs.Transactions.Should().BeEmpty();
        VerifyNothingSaved();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Fact]
    public async Task Deposit_WithADateTheDomainRefuses_ShowsTheAllowedDatesOnTheDateField()
    {
        // Arrange: tomorrow in New York
        var portfolio = ArrangePortfolio();
        var input = new RecordDepositInput { Amount = 1500m, Date = Today.AddDays(1) };

        // Act
        var result = await _sut.Deposit(portfolio.PortfolioId, input, CancellationToken.None);

        // Assert: under any other key the message wouldn't appear beside the date. The dates on offer still end
        // today, not at the refused date.
        var model = UnwrapDepositView(result);
        model.Deposit.Should().BeSameAs(input);
        model.LatestDate.Should().Be(Today);
        _sut.ModelState[DateKey]!.Errors.Select(error => error.ErrorMessage)
            .Should().Equal("Enter a date from Jan 1, 1900 to Dec 10, 2026 (today in New York).");
        VerifyNothingSaved();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    [Fact]
    public async Task Deposit_PassesCancellationTokenToTheHandler()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var portfolio = ArrangePortfolio();
        var input = new RecordDepositInput { Amount = 1500m, Date = Today };

        // Act
        await _sut.Deposit(portfolio.PortfolioId, input, cts.Token);

        // Assert
        _repositoryMock.Verify(x => x.GetPortfolioByIdAsync(portfolio.PortfolioId, cts.Token), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task Deposit_WhenSavingFails_LetsTheExceptionPropagate()
    {
        // Arrange: only a missing portfolio and a refused date have answers of their own
        var portfolio = ArrangePortfolio();
        _unitOfWorkMock
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Save failed."));
        var input = new RecordDepositInput { Amount = 1500m, Date = Today };

        // Act
        var act = () => _sut.Deposit(portfolio.PortfolioId, input, CancellationToken.None);

        // Assert
        await act.Should().ThrowExactlyAsync<InvalidOperationException>();
        _sut.TempData.TakeAlerts().Should().BeEmpty();
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The controller with the real handlers over mocked ports, so it's tested with what it actually calls, and a clock
    /// stopped at <paramref name="now"/>.
    /// </summary>
    private PortfoliosController CreateController(DateTimeOffset now)
    {
        var timeProvider = new FixedTimeProvider(now);
        return new PortfoliosController(
            new GetPortfoliosHandler(_queriesMock.Object, _currentUserMock.Object),
            new CreatePortfolioHandler(
                _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object, timeProvider),
            new GetPortfolioDetailsHandler(_queriesMock.Object, _currentUserMock.Object),
            new RecordDepositHandler(
                _repositoryMock.Object, _unitOfWorkMock.Object, _currentUserMock.Object, timeProvider),
            timeProvider)
        {
            // Alerts go into TempData; the provider only matters when a real request saves them.
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };
    }

    /// <summary>
    /// A USD portfolio named "Retirement" that the repository finds by its id. The query that fills the form finds it
    /// for its owner only, as the real one does; the signed-in user owns it unless a test says otherwise.
    /// </summary>
    private Portfolio ArrangePortfolio(Guid? ownerId = null)
    {
        var portfolio = new Portfolio(ownerId ?? _userId, "Retirement", new CurrencyCode("USD"), Now);
        _repositoryMock
            .Setup(x => x.GetPortfolioByIdAsync(portfolio.PortfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(portfolio);
        _queriesMock
            .Setup(x => x.GetDetailsAsync(portfolio.UserId, portfolio.PortfolioId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PortfolioDetails(
                portfolio.PortfolioId, portfolio.Name, portfolio.Currency, Now, Transactions: []));
        return portfolio;
    }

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

    /// <summary>The Deposit view with a 200 and its model.</summary>
    private static RecordDepositViewModel UnwrapDepositView(IActionResult result)
    {
        var view = result.Should().BeOfType<ViewResult>().Subject;
        (view.ViewName ?? "Deposit").Should().Be("Deposit"); // null means the action's own name
        view.StatusCode.Should().BeNull(); // 200
        return view.Model.Should().BeOfType<RecordDepositViewModel>().Subject;
    }

    private static void ShouldRedirectToDetails(IActionResult result, Guid portfolioId)
    {
        var redirect = result.Should().BeOfType<RedirectToActionResult>().Subject;
        redirect.ActionName.Should().Be(nameof(PortfoliosController.Details));
        (redirect.ControllerName ?? "Portfolios").Should().Be("Portfolios"); // null means this controller
        redirect.RouteValues.Should().Contain("id", portfolioId);
    }

    private void VerifyNoPortfolioLoaded() =>
        _repositoryMock.Verify(
            x => x.GetPortfolioByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    private void VerifyNothingSaved()
    {
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<Portfolio>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
