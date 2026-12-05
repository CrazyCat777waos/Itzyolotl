using Itzyolotl.Application.Orders;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Integration.Tests.Support;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class GetOrderHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    private GetOrderHandler CreateHandler(Itzyolotl.Infrastructure.Persistence.AppDbContext db) =>
        new(db, new WaitEstimateService(db, Clock));

    [Fact]
    public async Task Un_id_desconocido_devuelve_null()
    {
        await using var db = Fixture.CreateContext();

        Assert.Null(await CreateHandler(db).HandleAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Un_pedido_pagado_incluye_su_espera_estimada()
    {
        await using var seed = Fixture.CreateContext();
        var menu = await TestMenu.SeedAsync(seed);

        var order = NewOrder("Ana", Clock.GetUtcNow().AddMinutes(-2), TestMenu.Line(menu.Crepa));
        order.MarkPaid(Clock.GetUtcNow().AddMinutes(-1));
        seed.Orders.Add(order);
        await seed.SaveChangesAsync();

        await using var db = Fixture.CreateContext();
        var dto = await CreateHandler(db).HandleAsync(order.IdempotencyKey, CancellationToken.None);

        Assert.Equal(new WaitEstimateDto(10, 15, 0), dto!.Wait);
    }

    [Fact]
    public async Task Un_pedido_entregado_no_incluye_espera()
    {
        await using var seed = Fixture.CreateContext();
        var menu = await TestMenu.SeedAsync(seed);

        var order = NewOrder("Ana", Clock.GetUtcNow().AddMinutes(-20), TestMenu.Line(menu.Crepa));
        order.MarkPaid(Clock.GetUtcNow().AddMinutes(-19));
        order.StartPreparation(Clock.GetUtcNow().AddMinutes(-18));
        order.MarkReady(Clock.GetUtcNow().AddMinutes(-8));
        order.MarkDelivered(Clock.GetUtcNow().AddMinutes(-7));
        seed.Orders.Add(order);
        await seed.SaveChangesAsync();

        await using var db = Fixture.CreateContext();
        var dto = await CreateHandler(db).HandleAsync(order.IdempotencyKey, CancellationToken.None);

        Assert.Equal(OrderStatusDto.Delivered, dto!.Status);
        Assert.Null(dto.Wait);
    }
}