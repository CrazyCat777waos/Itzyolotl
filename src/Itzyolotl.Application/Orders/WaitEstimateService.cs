using Itzyolotl.Application.Abstractions;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Entities;
using Itzyolotl.Domain.Waiting;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Application.Orders;

public sealed class WaitEstimateService(IAppDbContext db, TimeProvider timeProvider)
{
    /// <summary>Espera de un pedido que todavía no está en la cola ("si pagas ahora").</summary>
    public async Task<WaitEstimateDto> ForNewOrderAsync(
        IReadOnlyList<WorkItem> items,
        CancellationToken cancellationToken)
    {
        var (active, settings) = await LoadAsync(cancellationToken);

        var estimate = WaitEstimator.ForNewOrder(
            active.Select(QueuedOrder.From),
            items,
            settings,
            timeProvider.GetUtcNow());

        return ToDto(estimate);
    }

    /// <summary>Espera de un pedido existente; null si ya no hay nada que estimar.</summary>
    public async Task<WaitEstimateDto?> ForOrderAsync(Order order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (order.Status == OrderStatus.PendingPayment)
        {
            var items = order.Lines.Select(WorkItem.From).ToList();

            return await ForNewOrderAsync(items, cancellationToken);
        }

        if (order.Status is not (OrderStatus.Paid or OrderStatus.InPreparation))
        {
            return null;
        }

        var (active, settings) = await LoadAsync(cancellationToken);

        var index = active.FindIndex(o => o.IdempotencyKey == order.IdempotencyKey);

        if (index < 0)
        {
            // El pedido cambio de estado entre las dos consultas: no hay estimado que dar.
            return null;
        }

        var queue = active.Select(QueuedOrder.From).ToList();

        var estimate = WaitEstimator.ForQueuedOrder(
            queue,
            queue[index],
            settings,
            timeProvider.GetUtcNow());

        return ToDto(estimate);
    }

    private async Task<(List<Order> Active, StoreSettings Settings)> LoadAsync(
        CancellationToken cancellationToken)
    {
        var active = await db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .Where(o => o.Status == OrderStatus.Paid || o.Status == OrderStatus.InPreparation)
            .ToListAsync(cancellationToken);

        var settings = await db.Settings
            .AsNoTracking()
            .SingleAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);

        return (active, settings);
    }

    private static WaitEstimateDto ToDto(WaitEstimate estimate) =>
        new(estimate.MinMinutes, estimate.MaxMinutes, estimate.OrdersAhead);
}