using Itzyolotl.Domain.Entities;
using Itzyolotl.Integration.Tests.Support;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public sealed class MigrationsTests(SqlServerFixture fixture) : DatabaseTestBase(fixture)
{
    [Fact]
    public async Task Las_migraciones_siembran_la_configuracion_con_capacidad_uno_por_estacion()
    {
        await using var db = Fixture.CreateContext();

        var settings = await db.Settings.SingleAsync();

        Assert.Equal(StoreSettings.SingletonId, settings.Id);
        Assert.Equal(1, settings.CapacityFor(PreparationStation.Crepes));
        Assert.Equal(1, settings.CapacityFor(PreparationStation.CoffeeAndPaninis));
        Assert.Equal(1, settings.CapacityFor(PreparationStation.Back));
    }
}