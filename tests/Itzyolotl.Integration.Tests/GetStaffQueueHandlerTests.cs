using Itzyolotl.Application.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Integration.Tests.Support;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class GetStaffQueueHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    [Fact]
    public async Task La_cola_solo_tiene_pedidos_activos_ordenados_por_pago_o_creacion()
    {
        var t0 = Clock.GetUtcNow();

        await using (var seed = Fixture.CreateContext())
        {
            var menu = await TestMenu.SeedAsync(seed);
            OrderLine Linea() => TestMenu.Line(menu.Crepa);

            var pagadoTarde = NewOrder("Pagado tarde", t0, Linea());
            pagadoTarde.MarkPaid(t0.AddMinutes(10));

            var pendiente = NewOrder("Pendiente", t0.AddMinutes(1), Linea());

            var pagadoTemprano = NewOrder("Pagado temprano", t0.AddMinutes(2), Linea());
            pagadoTemprano.MarkPaid(t0.AddMinutes(3));

            var entregado = NewOrder("Entregado", t0, Linea());
            entregado.MarkPaid(t0.AddMinutes(1));
            entregado.StartPreparation(t0.AddMinutes(2));
            entregado.MarkReady(t0.AddMinutes(3));
            entregado.MarkDelivered(t0.AddMinutes(4));

            var cancelado = NewOrder("Cancelado", t0, Linea());
            cancelado.Cancel("Error", t0.AddMinutes(1));

            seed.Orders.AddRange(pagadoTarde, pendiente, pagadoTemprano, entregado, cancelado);
            await seed.SaveChangesAsync();
        }

        await using var db = Fixture.CreateContext();
        var queue = await new GetStaffQueueHandler(db).HandleAsync(CancellationToken.None);

        Assert.Equal(
            ["Pendiente", "Pagado temprano", "Pagado tarde"],
            queue.Select(order => order.CustomerName).ToArray());
    }
}