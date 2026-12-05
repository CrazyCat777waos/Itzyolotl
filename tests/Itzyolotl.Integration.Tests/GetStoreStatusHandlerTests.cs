using Itzyolotl.Application.Store;
using Itzyolotl.Contracts.Store;
using Itzyolotl.Integration.Tests.Support;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class GetStoreStatusHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    private async Task<StoreStatusDto> GetStatusAsync()
    {
        await using var db = Fixture.CreateContext();

        return await new GetStoreStatusHandler(db, Clock).HandleAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Abierto_y_sin_pausa_acepta_pedidos()
    {
        var status = await GetStatusAsync();

        Assert.True(status.IsOpen);
        Assert.True(status.AcceptingOrders);
        Assert.False(status.OrdersPaused);
    }

    [Fact]
    public async Task Pausado_no_acepta_pedidos_aunque_este_abierto()
    {
        await SetControlsAsync(ordersPaused: true, busyMode: false);

        var status = await GetStatusAsync();

        Assert.True(status.IsOpen);
        Assert.False(status.AcceptingOrders);
        Assert.True(status.OrdersPaused);
    }

    [Fact]
    public async Task Cerrado_no_acepta_pedidos_salvo_que_el_administrador_lo_permita()
    {
        Clock.Advance(TimeSpan.FromHours(7));

        var closed = await GetStatusAsync();

        Assert.False(closed.IsOpen);
        Assert.False(closed.AcceptingOrders);

        await SetControlsAsync(ordersPaused: false, busyMode: false, acceptWhenClosed: true);

        var allowed = await GetStatusAsync();

        Assert.False(allowed.IsOpen);
        Assert.True(allowed.AcceptingOrders);
    }

    [Fact]
    public async Task El_modo_ocupado_se_informa_sin_bloquear_pedidos()
    {
        await SetControlsAsync(ordersPaused: false, busyMode: true);

        var status = await GetStatusAsync();

        Assert.True(status.BusyMode);
        Assert.True(status.AcceptingOrders);
    }
}