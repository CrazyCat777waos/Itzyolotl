using Itzyolotl.Application.Store;
using Itzyolotl.Contracts.Store;
using Itzyolotl.Integration.Tests.Support;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class StoreControlsHandlerTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    [Fact]
    public async Task Por_defecto_no_esta_pausado_ni_ocupado()
    {
        await using var db = Fixture.CreateContext();

        var controls = await new StoreControlsHandler(db).GetAsync(CancellationToken.None);

        Assert.Equal(new StoreControlsDto(false, false), controls);
    }

    [Fact]
    public async Task Guardar_los_controles_persiste_ambos_valores()
    {
        await SetControlsAsync(ordersPaused: true, busyMode: true);

        await using (var db = Fixture.CreateContext())
        {
            var saved = await new StoreControlsHandler(db).GetAsync(CancellationToken.None);

            Assert.Equal(new StoreControlsDto(true, true), saved);
        }

        await SetControlsAsync(ordersPaused: false, busyMode: true);

        await using var check = Fixture.CreateContext();
        var updated = await new StoreControlsHandler(check).GetAsync(CancellationToken.None);

        Assert.Equal(new StoreControlsDto(false, true), updated);
    }
}