using Itzyolotl.Application.Store;
using Itzyolotl.Contracts.Store;
using Itzyolotl.Integration.Tests.Support;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class StoreControlsHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    [Fact]
    public async Task Por_defecto_no_esta_pausado_ni_ocupado_ni_acepta_con_local_cerrado()
    {
        await using var db = Fixture.CreateContext();

        var controls = await new StoreControlsHandler(db).GetAsync(CancellationToken.None);

        Assert.Equal(new StoreControlsDto(false, false, false), controls);
    }

    [Fact]
    public async Task Guardar_los_controles_persiste_los_tres_valores()
    {
        await SetControlsAsync(ordersPaused: true, busyMode: true, acceptWhenClosed: true);

        await using (var db = Fixture.CreateContext())
        {
            var saved = await new StoreControlsHandler(db).GetAsync(CancellationToken.None);

            Assert.Equal(new StoreControlsDto(true, true, true), saved);
        }

        await SetControlsAsync(ordersPaused: false, busyMode: true);

        await using var check = Fixture.CreateContext();
        var updated = await new StoreControlsHandler(check).GetAsync(CancellationToken.None);

        Assert.Equal(new StoreControlsDto(false, true, false), updated);
    }
}