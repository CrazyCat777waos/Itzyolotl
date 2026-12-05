using Itzyolotl.Application.Orders;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Integration.Tests.Support;
using Itzyolotl.Application.Store;
using Itzyolotl.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class CreateOrderHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    private CreateOrderHandler CreateHandler(AppDbContext db) =>
    new(db, Clock, Notifier, new GetStoreStatusHandler(db, Clock));

    private static CreateOrderRequest Request(Guid key, params (int ProductId, int Quantity)[] lines) =>
        new(
            key,
            "Ana",
            ServiceTypeDto.DineIn,
            lines.Select(l => new CreateOrderLineRequest(l.ProductId, l.Quantity, null)).ToList());

    private async Task<TestMenu> SeedMenuAsync()
    {
        await using var db = Fixture.CreateContext();

        return await TestMenu.SeedAsync(db);
    }

    [Fact]
    public async Task Crear_un_pedido_guarda_nombre_precio_estacion_y_minutos_del_servidor()
    {
        var menu = await SeedMenuAsync();
        var key = Guid.NewGuid();

        await using var db = Fixture.CreateContext();
        var handler = CreateHandler(db);

        var result = await handler.HandleAsync(Request(key, (menu.Crepa.Id, 2)), CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.Created, result.Outcome);
        Assert.Equal(130m, result.Order!.Total);

        await using var check = Fixture.CreateContext();
        var saved = await check.Orders.Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == key);
        var line = Assert.Single(saved.Lines);

        Assert.Equal(OrderStatus.PendingPayment, saved.Status);
        Assert.Equal(Clock.GetUtcNow(), saved.CreatedAt);
        Assert.Equal("Crepa de cajeta", line.ProductName);
        Assert.Equal(65m, line.UnitPrice);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(PreparationStation.Crepes, line.Station);
        Assert.Equal(10, line.PreparationMinutes);
    }

    [Fact]
    public async Task Cambiar_el_precio_del_producto_despues_no_altera_el_pedido_hecho()
    {
        var menu = await SeedMenuAsync();
        var key = Guid.NewGuid();

        await using (var db = Fixture.CreateContext())
        {
            var handler = CreateHandler(db);
            await handler.HandleAsync(Request(key, (menu.Crepa.Id, 1)), CancellationToken.None);
        }

        await using (var change = Fixture.CreateContext())
        {
            var product = await change.Products.SingleAsync(p => p.Id == menu.Crepa.Id);
            product.ChangePrice(99m);
            await change.SaveChangesAsync();
        }

        await using var check = Fixture.CreateContext();
        var saved = await check.Orders.Include(o => o.Lines).SingleAsync(o => o.IdempotencyKey == key);

        Assert.Equal(65m, Assert.Single(saved.Lines).UnitPrice);
    }

    [Fact]
    public async Task Repetir_la_misma_clave_devuelve_el_pedido_existente_sin_duplicar()
    {
        var menu = await SeedMenuAsync();
        var request = Request(Guid.NewGuid(), (menu.Capuchino.Id, 1));

        await using var first = Fixture.CreateContext();
        var created = await CreateHandler(first)
            .HandleAsync(request, CancellationToken.None);

        await using var second = Fixture.CreateContext();
        var repeated = await CreateHandler(second)
            .HandleAsync(request, CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.Created, created.Outcome);
        Assert.Equal(CreateOrderOutcome.AlreadyExists, repeated.Outcome);
        Assert.Equal(created.Order!.Id, repeated.Order!.Id);

        await using var check = Fixture.CreateContext();
        Assert.Equal(1, await check.Orders.CountAsync());

        // Solo el pedido nuevo avisa a la cola.
        Assert.Equal(1, Notifier.Calls);
    }

    [Fact]
    public async Task Dos_peticiones_simultaneas_con_la_misma_clave_crean_un_solo_pedido()
    {
        var menu = await SeedMenuAsync();
        var request = Request(Guid.NewGuid(), (menu.Frappe.Id, 1));

        await using var dbA = Fixture.CreateContext();
        await using var dbB = Fixture.CreateContext();

        var results = await Task.WhenAll(
            CreateHandler(dbA).HandleAsync(request, CancellationToken.None),
            CreateHandler(dbB).HandleAsync(request, CancellationToken.None));

        Assert.Single(results, r => r.Outcome == CreateOrderOutcome.Created);
        Assert.Single(results, r => r.Outcome == CreateOrderOutcome.AlreadyExists);

        await using var check = Fixture.CreateContext();
        Assert.Equal(1, await check.Orders.CountAsync());
    }

    [Fact]
    public async Task Un_producto_no_disponible_es_invalido_y_no_guarda_nada()
    {
        var menu = await SeedMenuAsync();

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (menu.Agotado.Id, 1)), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));

        await using var check = Fixture.CreateContext();
        Assert.Equal(0, await check.Orders.CountAsync());
        Assert.Equal(0, Notifier.Calls);
    }

    [Fact]
    public async Task Un_producto_inexistente_es_invalido()
    {
        await SeedMenuAsync();

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (999_999, 1)), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(OrderLimits.MaxQuantityPerLine + 1)]
    public async Task Una_cantidad_fuera_de_rango_es_invalida(int cantidad)
    {
        var menu = await SeedMenuAsync();

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (menu.Capuchino.Id, cantidad)), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
    [Fact]
    public async Task Con_los_pedidos_pausados_no_se_crea_uno_nuevo()
    {
        var menu = await SeedMenuAsync();
        await SetControlsAsync(ordersPaused: true, busyMode: false);

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (menu.Capuchino.Id, 1)), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));

        await using var check = Fixture.CreateContext();
        Assert.Equal(0, await check.Orders.CountAsync());
        Assert.Equal(0, Notifier.Calls);
    }

    [Fact]
    public async Task Con_los_pedidos_pausados_un_reintento_del_mismo_pedido_sigue_respondiendo()
    {
        var menu = await SeedMenuAsync();
        var request = Request(Guid.NewGuid(), (menu.Capuchino.Id, 1));

        await using (var first = Fixture.CreateContext())
        {
            await CreateHandler(first)
                .HandleAsync(request, CancellationToken.None);
        }

        await SetControlsAsync(ordersPaused: true, busyMode: false);

        await using var second = Fixture.CreateContext();
        var repeated = await CreateHandler(second)
            .HandleAsync(request, CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.AlreadyExists, repeated.Outcome);
        Assert.NotNull(repeated.Order);
    }

    [Fact]
    public async Task Al_reanudar_los_pedidos_se_vuelven_a_aceptar()
    {
        var menu = await SeedMenuAsync();
        var request = Request(Guid.NewGuid(), (menu.Capuchino.Id, 1));

        await SetControlsAsync(ordersPaused: true, busyMode: false);

        await using (var paused = Fixture.CreateContext())
        {
            var rejected = await CreateHandler(paused)
                .HandleAsync(request, CancellationToken.None);

            Assert.Null(rejected.Order);
        }

        await SetControlsAsync(ordersPaused: false, busyMode: false);

        await using var resumed = Fixture.CreateContext();
        var accepted = await CreateHandler(resumed)
            .HandleAsync(request, CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.Created, accepted.Outcome);
    }
    [Fact]
    public async Task Con_el_local_cerrado_no_se_aceptan_pedidos()
    {
        var menu = await SeedMenuAsync();
        Clock.Advance(TimeSpan.FromHours(7)); // 03:00 hora local: cerrado

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (menu.Capuchino.Id, 1)), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));

        await using var check = Fixture.CreateContext();
        Assert.Equal(0, await check.Orders.CountAsync());
    }

    [Fact]
    public async Task Con_el_local_cerrado_el_administrador_puede_permitir_pedidos()
    {
        var menu = await SeedMenuAsync();
        Clock.Advance(TimeSpan.FromHours(7));
        await SetControlsAsync(ordersPaused: false, busyMode: false, acceptWhenClosed: true);

        await using var db = Fixture.CreateContext();
        var result = await CreateHandler(db)
            .HandleAsync(Request(Guid.NewGuid(), (menu.Capuchino.Id, 1)), CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.Created, result.Outcome);
    }

    [Fact]
    public async Task Al_llegar_la_hora_de_apertura_se_aceptan_pedidos_sin_intervencion()
    {
        var menu = await SeedMenuAsync();
        var request = Request(Guid.NewGuid(), (menu.Capuchino.Id, 1));

        Clock.Advance(TimeSpan.FromHours(7)); // 03:00: cerrado

        await using (var closed = Fixture.CreateContext())
        {
            var rejected = await CreateHandler(closed).HandleAsync(request, CancellationToken.None);

            Assert.Null(rejected.Order);
        }

        Clock.Advance(TimeSpan.FromHours(5.5)); // 08:30: ya abrio

        await using var open = Fixture.CreateContext();
        var accepted = await CreateHandler(open).HandleAsync(request, CancellationToken.None);

        Assert.Equal(CreateOrderOutcome.Created, accepted.Outcome);
    }
}