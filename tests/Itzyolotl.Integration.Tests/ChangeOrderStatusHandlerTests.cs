using Itzyolotl.Application.Orders;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Integration.Tests.Support;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class ChangeOrderStatusHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    private async Task<Guid> SeedPendingOrderAsync()
    {
        await using var db = Fixture.CreateContext();
        var menu = await TestMenu.SeedAsync(db);

        var order = NewOrder("Ana", Clock.GetUtcNow(), TestMenu.Line(menu.Crepa));
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        return order.IdempotencyKey;
    }

    private async Task<ChangeOrderStatusResult> ActAsync(Guid id, OrderAction action, string? reason = null)
    {
        await using var db = Fixture.CreateContext();
        var handler = new ChangeOrderStatusHandler(db, Clock, Notifier);

        return await handler.HandleAsync(id, new OrderActionRequest(action, reason), CancellationToken.None);
    }

    private async Task<Order> LoadAsync(Guid id)
    {
        await using var db = Fixture.CreateContext();

        return await db.Orders.Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == id);
    }

    [Fact]
    public async Task El_flujo_completo_guarda_cada_estado_y_su_hora()
    {
        var id = await SeedPendingOrderAsync();
        var start = Clock.GetUtcNow();

        OrderAction[] actions =
        [
            OrderAction.MarkPaid,
            OrderAction.StartPreparation,
            OrderAction.MarkReady,
            OrderAction.MarkDelivered
        ];

        foreach (var action in actions)
        {
            Clock.Advance(TimeSpan.FromMinutes(1));

            var result = await ActAsync(id, action);

            Assert.Equal(ChangeOrderOutcome.Ok, result.Outcome);
        }

        var saved = await LoadAsync(id);

        Assert.Equal(OrderStatus.Delivered, saved.Status);
        Assert.Equal(start.AddMinutes(1), saved.PaidAt);
        Assert.Equal(start.AddMinutes(2), saved.PreparationStartedAt);
        Assert.Equal(start.AddMinutes(3), saved.ReadyAt);
        Assert.Equal(start.AddMinutes(4), saved.DeliveredAt);
        Assert.Equal(4, Notifier.Calls);
    }

    [Fact]
    public async Task Una_accion_que_no_corresponde_al_estado_devuelve_conflicto_sin_cambiar_nada()
    {
        var id = await SeedPendingOrderAsync();

        var result = await ActAsync(id, OrderAction.StartPreparation);

        Assert.Equal(ChangeOrderOutcome.Conflict, result.Outcome);
        Assert.Equal(OrderStatus.PendingPayment, (await LoadAsync(id)).Status);
        Assert.Equal(0, Notifier.Calls);
    }

    [Fact]
    public async Task Un_pedido_inexistente_devuelve_no_encontrado()
    {
        var result = await ActAsync(Guid.NewGuid(), OrderAction.MarkPaid);

        Assert.Equal(ChangeOrderOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task Cancelar_sin_motivo_no_cambia_el_pedido()
    {
        var id = await SeedPendingOrderAsync();

        var result = await ActAsync(id, OrderAction.Cancel, "   ");

        Assert.NotEqual(ChangeOrderOutcome.Ok, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Equal(OrderStatus.PendingPayment, (await LoadAsync(id)).Status);
    }

    [Fact]
    public async Task Cancelar_con_motivo_guarda_el_motivo_recortado()
    {
        var id = await SeedPendingOrderAsync();

        var result = await ActAsync(id, OrderAction.Cancel, "  El cliente se fue  ");

        Assert.Equal(ChangeOrderOutcome.Ok, result.Outcome);

        var saved = await LoadAsync(id);

        Assert.Equal(OrderStatus.Cancelled, saved.Status);
        Assert.Equal("El cliente se fue", saved.CancellationReason);
    }

    [Fact]
    public async Task Dos_trabajadores_sobre_el_mismo_pedido_el_segundo_recibe_conflicto_de_concurrencia()
    {
        var id = await SeedPendingOrderAsync();

        // Dos contextos = dos trabajadores que cargaron el pedido antes de que cualquiera guardara.
        await using var workerA = Fixture.CreateContext();
        await using var workerB = Fixture.CreateContext();

        var orderA = await workerA.Orders.Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == id);
        var orderB = await workerB.Orders.Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == id);

        orderA.MarkPaid(Clock.GetUtcNow());
        await workerA.SaveChangesAsync();

        orderB.MarkPaid(Clock.GetUtcNow());

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => workerB.SaveChangesAsync());
    }
}