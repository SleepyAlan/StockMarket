namespace StockMarket.IntegrationTests.Fixtures;

/// <summary>
/// Test classes marked <c>[Collection(DatabaseWebCollection.Name)]</c> share one <see cref="DatabaseWebFactory"/>,
/// and so one SQL Server container. xUnit runs the classes in a collection one after another.
/// </summary>
[CollectionDefinition(Name)]
public sealed class DatabaseWebCollection : ICollectionFixture<DatabaseWebFactory>
{
    public const string Name = "Database web app";
}
