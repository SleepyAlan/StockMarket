using FluentAssertions;
using StockMarket.Web.Controllers;
using StockMarket.Web.Models.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace StockMarket.Web.Tests.Controller;

public sealed class ErrorControllerTests
{
    private readonly ErrorController _sut = new()
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { TraceIdentifier = "trace-123" }
        }
    };

    #region  Unhandled
    [Fact]
    public void Unhandled_ReturnsSharedErrorViewWith500AndReference()
    {
        // Act
        var result = _sut.Unhandled();

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.ViewName.Should().Be("Error");
        view.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        var model = view.Model.Should().BeOfType<ErrorViewModel>().Subject;
        model.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        model.ShowRequestId.Should().BeTrue();
    }

    #endregion

    #region Status

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(503)]
    [InlineData(599)]
    public void Status_WhenCodeIsAnError_KeepsTheCode(int statusCode)
    {
        // Act
        var result = _sut.Status(statusCode);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.StatusCode.Should().Be(statusCode);
        view.Model.Should().BeOfType<ErrorViewModel>()
            .Which.StatusCode.Should().Be(statusCode);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(302)]
    [InlineData(600)]
    public void Status_WhenCodeIsNotAnError_RendersNotFound(int statusCode)
    {
        // Act
        var result = _sut.Status(statusCode);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public void Status_WhenNotFound_HidesReference()
    {
        // Act
        var result = _sut.Status(StatusCodes.Status404NotFound);

        // Assert
        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<ErrorViewModel>()
            .Which.ShowRequestId.Should().BeFalse();
    }

    #endregion
}