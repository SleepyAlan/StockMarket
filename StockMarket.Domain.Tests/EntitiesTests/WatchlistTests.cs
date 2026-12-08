using FluentAssertions;
using StockMarket.Domain.Entities;
using StockMarket.Domain.Exceptions;

namespace StockMarket.Domain.Tests.EntitiesTests;

public class WatchlistTests
{
    #region Constructor Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_GivenInvalidName_ShouldThrowArgumentException(string? invalidName)
    {
        // Arrange
        var userId = Guid.NewGuid();
        // Act
        Action act = () => new Watchlist(userId, invalidName!);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("name");
    }

    [Fact]
    public void Constructor_GivenEmptyUserId_ShouldThrowArgumentException()
    {
        // Arrange
        var emptyUserId = Guid.Empty;
        var name = "My WatchList";
        // Act
        Action act = () => new Watchlist(emptyUserId, name);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("userId");
    }

    [Fact]
    public void Constructor_GivenValidParameters_ShouldCreateWatchList()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var name = "My WatchList";
        // Act
        var watchList = new Watchlist(userId, name);
        // Assert
        watchList.UserId.Should().Be(userId);
        watchList.Name.Should().Be(name);
        watchList.Items.Should().BeEmpty();
        watchList.WatchlistId.Should().NotBeEmpty();
        watchList.CreatedAtUtc.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Constructor_GivenNameAtMaxLength_ShouldCreateWatchList()
    {
        // Arrange
        var name = new string('a', Watchlist.NameMaxLength);
        // Act
        var watchList = new Watchlist(Guid.NewGuid(), name);
        // Assert
        watchList.Name.Should().Be(name);
    }

    [Fact]
    public void Constructor_GivenMaxLengthNameWithSurroundingSpaces_ShouldTrimAndCreateWatchList()
    {
        // Arrange: spaces around the name don't count toward the limit
        var name = new string('a', Watchlist.NameMaxLength);
        // Act
        var watchList = new Watchlist(Guid.NewGuid(), "  " + name + "  ");
        // Assert
        watchList.Name.Should().Be(name);
    }

    [Fact]
    public void Constructor_GivenNameLongerThanMaxLength_ShouldThrowArgumentException()
    {
        // Arrange
        var name = new string('a', Watchlist.NameMaxLength + 1);
        // Act
        Action act = () => new Watchlist(Guid.NewGuid(), name);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("name");
    }

    #endregion

    #region AddStock Tests

    [Fact]
    public void AddStock_GivenValidStockListingId_ShouldAddStockToWatchList()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var stockListingId = Guid.NewGuid();
        // Act
        watchList.AddStock(stockListingId);
        // Assert
        watchList.Items.Should().ContainSingle(item => item.StockListingId == stockListingId);
    }

    [Fact]
    public void AddStock_GivenDuplicateStockListingId_ShouldThrowStockAlreadyInWatchlistException()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var stockListingId = Guid.NewGuid();
        watchList.AddStock(stockListingId);
        // Act
        Action act = () => watchList.AddStock(stockListingId);
        // Assert: its own type, so callers can tell it apart from EF Core's InvalidOperationException
        var thrown = act.Should().ThrowExactly<StockAlreadyInWatchlistException>().Which;
        thrown.WatchlistId.Should().Be(watchList.WatchlistId);
        thrown.StockListingId.Should().Be(stockListingId);
        thrown.Message.Should().Be(
            $"Stock listing '{stockListingId}' is already in watchlist '{watchList.WatchlistId}'.");
        watchList.Items.Should().ContainSingle(); // the first one is still there, once
    }

    [Fact]
    public void AddStock_GivenEmptyStockListingId_ShouldThrowArgumentException()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var emptyStockListingId = Guid.Empty;
        // Act
        Action act = () => watchList.AddStock(emptyStockListingId);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("stockListingId");
    }

    #endregion

    #region RemoveStock Tests

    [Fact]
    public void RemoveStock_GivenExistingStockListingId_ShouldRemoveStockFromWatchList()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var stockListingId = Guid.NewGuid();
        watchList.AddStock(stockListingId);
        // Act
        watchList.RemoveStock(stockListingId);
        // Assert
        watchList.Items.Should().NotContain(item => item.StockListingId == stockListingId);
    }

    [Fact]
    public void RemoveStock_GivenNonExistingStockListingId_ShouldThrowStockNotInWatchlistException()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var otherStockListingId = Guid.NewGuid();
        watchList.AddStock(otherStockListingId);
        var nonExistingStockListingId = Guid.NewGuid();
        // Act
        Action act = () => watchList.RemoveStock(nonExistingStockListingId);
        // Assert
        var thrown = act.Should().ThrowExactly<StockNotInWatchlistException>().Which;
        thrown.WatchlistId.Should().Be(watchList.WatchlistId);
        thrown.StockListingId.Should().Be(nonExistingStockListingId);
        thrown.Message.Should().Be(
            $"Stock listing '{nonExistingStockListingId}' is not in watchlist '{watchList.WatchlistId}'.");
        watchList.Items.Should().ContainSingle(item => item.StockListingId == otherStockListingId);
    }

    [Fact]
    public void RemoveStock_GivenEmptyStockListingId_ShouldThrowStockNotInWatchlistException()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var emptyStockListingId = Guid.Empty;
        // Act
        Action act = () => watchList.RemoveStock(emptyStockListingId);
        // Assert: an empty id is never in the list, so it's the same outcome as any other missing id
        act.Should().ThrowExactly<StockNotInWatchlistException>()
            .Which.StockListingId.Should().Be(Guid.Empty);
    }

    #endregion

    #region RenameStock Tests

    [Fact]
    public void Rename_GivenValidNewName_ShouldRenameWatchList()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var newName = "Renamed WatchList";
        // Act
        watchList.Rename(newName);
        // Assert
        watchList.Name.Should().Be(newName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Rename_GivenInvalidNewName_ShouldThrowArgumentException(string? invalidNewName)
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        // Act
        Action act = () => watchList.Rename(invalidNewName!);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("newName");
    }

    [Fact]
    public void Rename_GivenNameAtMaxLength_ShouldRenameWatchList()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var newName = new string('a', Watchlist.NameMaxLength);
        // Act
        watchList.Rename(newName);
        // Assert
        watchList.Name.Should().Be(newName);
    }

    [Fact]
    public void Rename_GivenMaxLengthNameWithSurroundingSpaces_ShouldTrimAndRename()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var newName = new string('a', Watchlist.NameMaxLength);
        // Act
        watchList.Rename("  " + newName + "  ");
        // Assert
        watchList.Name.Should().Be(newName);
    }

    [Fact]
    public void Rename_GivenNameLongerThanMaxLength_ShouldThrowArgumentExceptionAndKeepName()
    {
        // Arrange
        var watchList = new Watchlist(Guid.NewGuid(), "My WatchList");
        var newName = new string('a', Watchlist.NameMaxLength + 1);
        // Act
        Action act = () => watchList.Rename(newName);
        // Assert
        act.Should().Throw<ArgumentException>().And.ParamName.Should().Be("newName");
        watchList.Name.Should().Be("My WatchList");
    }

    #endregion
}
