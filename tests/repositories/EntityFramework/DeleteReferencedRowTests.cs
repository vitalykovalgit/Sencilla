using Microsoft.Data.SqlClient;
using Sencilla.Repository.EntityFramework.Tests.Infrastructure;

namespace Sencilla.Repository.EntityFramework.Tests;

/// <summary>
/// A row other rows still point at, deleted on a real SQL Server — the only provider here that keeps a REFERENCE
/// constraint. The database refuses the delete; the repository answers 409 with the reason instead of a 500 with none,
/// and the row stays. Both paths: by entity (SaveChanges) and by id (ExecuteDelete).
/// </summary>
public class DeleteReferencedRowTests : IAsyncLifetime
{
    private readonly TestDbContext Db;
    private readonly TestDeleteRepository Repository;

    public DeleteReferencedRowTests()
    {
        var database = new SqlConnectionStringBuilder(SqlServerFactAttribute.ConnectionString) { InitialCatalog = $"sencilla_delete_{Guid.NewGuid():N}" };
        Db = new TestDbContext(new DbContextOptionsBuilder<TestDbContext>().UseSqlServer(database.ConnectionString).Options);
        Repository = new TestDeleteRepository(new RepositoryDependency(Mock.Of<IServiceProvider>(), Mock.Of<IEventDispatcher>(), Mock.Of<ICommandDispatcher>()), Db);
    }

    public Task InitializeAsync() => Db.Database.EnsureCreatedAsync();

    public async Task DisposeAsync()
    {
        await Db.Database.EnsureDeletedAsync();
        await Db.DisposeAsync();
    }

    [SqlServerFact]
    public async Task DeleteByEntity_OfARowStillReferenced_IsAConflict_AndTheRowStays()
    {
        var product = await SeedReferencedProduct();

        var conflict = await Assert.ThrowsAsync<ConflictException>(() => Repository.Delete(product));

        Assert.Contains(nameof(TestProduct), conflict.Message);
        Assert.Single(await Db.Products.AsNoTracking().ToListAsync());
    }

    [SqlServerFact]
    public async Task DeleteById_OfARowStillReferenced_IsAConflict_AndTheRowStays()
    {
        var product = await SeedReferencedProduct();

        await Assert.ThrowsAsync<ConflictException>(() => Repository.Delete(product.Id));

        Assert.Single(await Db.Products.AsNoTracking().ToListAsync());
    }

    /// <summary>A product, and an order line pointing at it through a foreign key — the table exists only in this test's database.</summary>
    private async Task<TestProduct> SeedReferencedProduct()
    {
        var product = new TestProduct { Name = "carried" };
        Db.Products.Add(product);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        await Db.Database.ExecuteSqlRawAsync($"""
            CREATE TABLE [OrderLine] ([Id] INT NOT NULL PRIMARY KEY, [ProductId] INT NOT NULL REFERENCES [{nameof(TestProduct)}]([Id]));
            INSERT INTO [OrderLine] ([Id], [ProductId]) VALUES (1, {product.Id});
            """);

        return product;
    }
}
