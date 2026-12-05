using Itzyolotl.Application.Orders;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Domain.Waiting;
using Itzyolotl.Infrastructure.Persistence;
using Itzyolotl.Integration.Tests.Support;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class WaitEstimateServiceTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    private async Task<(TestMenu Menu, Order PagadoAntes)> SeedCrepaPagadaAsync()
    {
        await using var db = Fixture.CreateContext();
        var menu = await TestMenu.SeedAsync(db);

        var order = NewOrder("Primero", Clock.GetUtcNow().AddMinutes(-10), TestMenu.Line(menu.Crepa));
        order.MarkPaid(Clock.GetUtcNow().AddMinutes(-9));

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        return (menu, order);
    }

    private static Task<Order> LoadAsync(AppDbContext db, Guid id) =>
        db.Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == id);

    [Fact]
    public async Task Un_pedido_pagado_espera_a_los_de_adelante_en_su_misma_estacion()
    {
        var (menu, _) = await SeedCrepaPagadaAsync();

        await using var db = Fixture.CreateContext();

        var segundo = NewOrder("Segundo", Clock.GetUtcNow().AddMinutes(-5), TestMenu.Line(menu.Crepa));
        segundo.MarkPaid(Clock.GetUtcNow().AddMinutes(-4));
        db.Orders.Add(segundo);
        await db.SaveChangesAsync();

        var order = await LoadAsync(db, segundo.IdempotencyKey);
        var estimate = await new WaitEstimateService(db, Clock).ForOrderAsync(order, CancellationToken.None);

        // 10 min de la primera crepa + 10 de la propia = 20; con +30 % y a multiplos de 5: 20-30.
        Assert.Equal(new WaitEstimateDto(20, 30, 1), estimate);
    }

    [Fact]
    public async Task Un_pedido_nuevo_de_otra_estacion_no_espera_a_la_crepa()
    {
        await SeedCrepaPagadaAsync();

        await using var db = Fixture.CreateContext();
        var estimate = await new WaitEstimateService(db, Clock).ForNewOrderAsync(
            [new WorkItem(PreparationStation.Back, 6, 1)],
            CancellationToken.None);

        Assert.Equal(new WaitEstimateDto(5, 10, 1), estimate);
    }

    [Fact]
    public async Task Un_pedido_pendiente_de_pago_recibe_el_estimado_si_paga_ahora()
    {
        var (menu, _) = await SeedCrepaPagadaAsync();

        await using var db = Fixture.CreateContext();

        var pendiente = NewOrder("Pendiente", Clock.GetUtcNow(), TestMenu.Line(menu.Crepa));
        db.Orders.Add(pendiente);
        await db.SaveChangesAsync();

        var order = await LoadAsync(db, pendiente.IdempotencyKey);
        var estimate = await new WaitEstimateService(db, Clock).ForOrderAsync(order, CancellationToken.None);

        Assert.Equal(new WaitEstimateDto(20, 30, 1), estimate);
    }

    [Fact]
    public async Task Un_pedido_listo_ya_no_tiene_estimado()
    {
        await using var db = Fixture.CreateContext();
        var menu = await TestMenu.SeedAsync(db);

        var listo = NewOrder("Listo", Clock.GetUtcNow().AddMinutes(-10), TestMenu.Line(menu.Crepa));
        listo.MarkPaid(Clock.GetUtcNow().AddMinutes(-9));
        listo.StartPreparation(Clock.GetUtcNow().AddMinutes(-8));
        listo.MarkReady(Clock.GetUtcNow().AddMinutes(-1));
        db.Orders.Add(listo);
        await db.SaveChangesAsync();

        var order = await LoadAsync(db, listo.IdempotencyKey);
        var estimate = await new WaitEstimateService(db, Clock).ForOrderAsync(order, CancellationToken.None);

        Assert.Null(estimate);
    }

    [Fact]
    public async Task Usa_la_capacidad_guardada_en_la_base()
    {
        var (menu, _) = await SeedCrepaPagadaAsync();

        await SetCrepesCapacityAsync(2);

        try
        {
            await using var db = Fixture.CreateContext();
            var estimate = await new WaitEstimateService(db, Clock).ForNewOrderAsync(
                [new WorkItem(menu.Crepa.Station, menu.Crepa.PreparationMinutes, 1)],
                CancellationToken.None);

            // Con dos puestos de crepas la segunda no espera a la primera.
            Assert.Equal(new WaitEstimateDto(10, 15, 1), estimate);
        }
        finally
        {
            await SetCrepesCapacityAsync(1);
        }
    }

    private async Task SetCrepesCapacityAsync(int capacity)
    {
        await using var db = Fixture.CreateContext();
        var settings = await db.Settings.SingleAsync();

        settings.ChangeCapacity(PreparationStation.Crepes, capacity);
        await db.SaveChangesAsync();
    }
    [Fact]
    public async Task El_modo_ocupado_agranda_el_estimado()
    {
        var (menu, _) = await SeedCrepaPagadaAsync();
        await SetControlsAsync(ordersPaused: false, busyMode: true);

        await using var db = Fixture.CreateContext();
        var estimate = await new WaitEstimateService(db, Clock).ForNewOrderAsync(
            [new WorkItem(menu.Crepa.Station, menu.Crepa.PreparationMinutes, 1)],
            CancellationToken.None);

        // 10 + 10 = 20 min; con +30 % son 26: de 25 a 35 (sin modo ocupado serian 20-30).
        Assert.Equal(new WaitEstimateDto(25, 35, 1), estimate);
    }
}