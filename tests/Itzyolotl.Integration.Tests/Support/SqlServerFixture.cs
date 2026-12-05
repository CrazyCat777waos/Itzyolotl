using Itzyolotl.Infrastructure.Persistence;
using Itzyolotl.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace Itzyolotl.Integration.Tests.Support;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").Build();

    public async Task InitializeAsync()
    {
        await container.StartAsync();

        // Las mismas migraciones que usa la Api real.
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    public AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(container.GetConnectionString())
            .Options);

    public async Task ResetAsync()
    {
        await using var db = CreateContext();

        // Orden por las llaves foraneas: las lineas caen en cascada con sus pedidos.
        await db.Orders.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();

        await db.OpeningPeriods.ExecuteDeleteAsync();
        db.OpeningPeriods.AddRange(
            Enum.GetValues<DayOfWeek>()
                .Select(day => new OpeningPeriod(day, new TimeOnly(8, 0), new TimeOnly(23, 0))));
        await db.SaveChangesAsync();

        await db.Settings.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.OrdersPaused, false)
            .SetProperty(x => x.BusyMode, false)
            .SetProperty(x => x.AcceptOrdersWhenClosed, false));
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}