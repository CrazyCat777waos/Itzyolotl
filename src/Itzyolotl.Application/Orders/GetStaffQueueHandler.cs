using Itzyolotl.Application.Abstractions;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Domain.Waiting;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Application.Orders;

public sealed class GetStaffQueueHandler(IAppDbContext db, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<OrderDto>> HandleAsync(CancellationToken cancellationToken)
    {
        // Pedidos activos = los anteriores a Delivered (los valores del enum son fijos a proposito).
        var orders = await db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .Where(o => o.Status < OrderStatus.Delivered)
            .OrderBy(o => o.PaidAt ?? o.CreatedAt)
            .ToListAsync(cancellationToken);

        var settings = await db.Settings
            .AsNoTracking()
            .SingleAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);

        var now = timeProvider.GetUtcNow();

        // Solo los pagados y en preparacion estan realmente en la cola de trabajo.
        var inQueue = orders
            .Where(o => o.Status is OrderStatus.Paid or OrderStatus.InPreparation)
            .Select(o => (o.IdempotencyKey, Queued: QueuedOrder.From(o)))
            .ToList();

        var queue = inQueue.Select(item => item.Queued).ToList();

        var waits = inQueue.ToDictionary(
            item => item.IdempotencyKey,
            item =>
            {
                var estimate = WaitEstimator.ForQueuedOrder(queue, item.Queued, settings, now);

                return new WaitEstimateDto(estimate.MinMinutes, estimate.MaxMinutes, estimate.OrdersAhead);
            });

        return orders
            .Select(order => waits.TryGetValue(order.IdempotencyKey, out var wait)
                ? order.ToDto() with { Wait = wait }
                : order.ToDto())
            .ToList();
    }
}