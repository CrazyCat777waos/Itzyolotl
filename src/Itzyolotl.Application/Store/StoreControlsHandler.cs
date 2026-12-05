using Itzyolotl.Application.Abstractions;
using Itzyolotl.Contracts.Store;
using Itzyolotl.Domain.Entities;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Application.Store;

public sealed class StoreControlsHandler(IAppDbContext db)
{
    public async Task<StoreControlsDto> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await db.Settings
            .AsNoTracking()
            .SingleAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);

        return ToDto(settings);
    }

    public async Task<StoreControlsDto> SetAsync(
        StoreControlsDto request,
        CancellationToken cancellationToken)
    {
        var settings = await db.Settings
            .SingleAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);

        settings.SetOrdersPaused(request.OrdersPaused);
        settings.SetBusyMode(request.BusyMode);
        settings.SetAcceptOrdersWhenClosed(request.AcceptOrdersWhenClosed);

        await db.SaveChangesAsync(cancellationToken);

        return ToDto(settings);
    }

    private static StoreControlsDto ToDto(StoreSettings settings) =>
        new(settings.OrdersPaused, settings.BusyMode, settings.AcceptOrdersWhenClosed);
}