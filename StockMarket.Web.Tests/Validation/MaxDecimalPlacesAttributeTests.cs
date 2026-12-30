using FluentAssertions;
using StockMarket.Web.Validation;
using System.Globalization;

namespace StockMarket.Web.Tests.Validation;

public sealed class MaxDecimalPlacesAttributeTests
{
    [Theory]
    [InlineData("1500")]
    [InlineData("12.5")]
    [InlineData("12.34")]
    [InlineData("12.500")] // judged by value: a trailing zero isn't a third decimal
    [InlineData("-12.34")]
    public void IsValid_WithinTheLimit_ReturnsTrue(string value)
    {
        // Act
        var isValid = new MaxDecimalPlacesAttribute(2).IsValid(Number(value));

        // Assert
        isValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("12.345")]
    [InlineData("0.001")]
    [InlineData("-12.345")]
    public void IsValid_OverTheLimit_ReturnsFalse(string value)
    {
        // Act
        var isValid = new MaxDecimalPlacesAttribute(2).IsValid(Number(value));

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("0.123456", true)]
    [InlineData("0.1234567", false)]
    public void IsValid_WithALimitOfSix_AllowsSix(string value, bool expected)
    {
        // Act: the limit is the attribute's argument, not always two
        var isValid = new MaxDecimalPlacesAttribute(6).IsValid(Number(value));

        // Assert
        isValid.Should().Be(expected);
    }

    [Fact]
    public void IsValid_WithNull_ReturnsTrue()
    {
        // Act
        var isValid = new MaxDecimalPlacesAttribute(2).IsValid(null);

        // Assert: a blank field is [Required]'s to report, so it gets one message, not two
        isValid.Should().BeTrue();
    }

    private static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
