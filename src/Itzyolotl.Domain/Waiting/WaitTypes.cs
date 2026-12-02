using Itzyolotl.Domain.Entities;

namespace Itzyolotl.Domain.Waiting;

/// <summary>Una línea de trabajo: en qué estación, cuántos minutos y cuántas unidades.</summary>
public readonly record struct WorkItem(
    PreparationStation Station,
    int PreparationMinutes,
    int Quantity)
{
    public static WorkItem From(OrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return new WorkItem(line.Station, line.PreparationMinutes, line.Quantity);
    }
}

/// <summary>Un pedido ya pagado y todavía sin terminar (en cola o en preparación).</summary>
public sealed record QueuedOrder(
    DateTimeOffset PaidAt,
    DateTimeOffset? PreparationStartedAt,
    IReadOnlyList<WorkItem> Items)
{
    public static QueuedOrder From(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (order.PaidAt is not { } paidAt)
        {
            throw new InvalidOperationException(
                "El pedido todavía no está pagado, así que no está en la cola.");
        }

        return new QueuedOrder(
            paidAt,
            order.PreparationStartedAt,
            order.Lines.Select(WorkItem.From).ToList());
    }
}

/// <summary>Rango de espera en minutos y cuántos pedidos hay antes.</summary>
public sealed record WaitEstimate(int MinMinutes, int MaxMinutes, int OrdersAhead);