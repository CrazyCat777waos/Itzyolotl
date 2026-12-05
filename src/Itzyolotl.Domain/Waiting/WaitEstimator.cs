using Itzyolotl.Domain.Entities;

namespace Itzyolotl.Domain.Waiting;

public static class WaitEstimator
{
    public const decimal AdditionalUnitFactor = 0.5m;
    public const decimal MinRemainingMinutes = 2m;
    public const decimal UpperRangeFactor = 1.3m;
    public const int RoundingStepMinutes = 5;

    private static readonly PreparationStation[] Stations =
    [
        PreparationStation.Crepes,
        PreparationStation.CoffeeAndPaninis,
        PreparationStation.Back
    ];

    /// <summary>Espera de un pedido que todavía no está en la cola ("si pagas ahora").</summary>
    public static WaitEstimate ForNewOrder(
        IEnumerable<QueuedOrder> activeOrders,
        IReadOnlyList<WorkItem> items,
        StoreSettings settings,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(activeOrders);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(settings);

        var queue = Sort(activeOrders);
        queue.Add(new QueuedOrder(now, null, items));

        var completions = Simulate(queue, settings, now);

        return ToEstimate(completions[^1] * LoadFactor(settings), queue.Count - 1);
    }

    /// <summary>Espera de un pedido que ya está en la cola. <paramref name="target"/> debe ser uno de los activos.</summary>
    public static WaitEstimate ForQueuedOrder(
        IEnumerable<QueuedOrder> activeOrders,
        QueuedOrder target,
        StoreSettings settings,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(activeOrders);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(settings);

        var queue = Sort(activeOrders);
        var index = queue.FindIndex(order => ReferenceEquals(order, target));

        if (index < 0)
        {
            throw new ArgumentException(
                "El pedido no está entre los pedidos activos.",
                nameof(target));
        }

        var completions = Simulate(queue, settings, now);

        return ToEstimate(completions[index] * LoadFactor(settings), index);
    }

    // En preparacion primero (por hora de inicio); despues los pagados, por hora de pago.
    private static List<QueuedOrder> Sort(IEnumerable<QueuedOrder> orders) =>
        orders
            .OrderBy(order => order.PreparationStartedAt is null ? 1 : 0)
            .ThenBy(order => order.PreparationStartedAt ?? order.PaidAt)
            .ToList();

    // Devuelve, para cada pedido de la cola, los minutos (desde ahora) en que queda listo.
    private static decimal[] Simulate(
        IReadOnlyList<QueuedOrder> queue,
        StoreSettings settings,
        DateTimeOffset now)
    {
        // Un arreglo por estacion: cada posicion es un "puesto" y guarda el minuto en que se libera.
        var servers = Stations.ToDictionary(
            station => station,
            station => new decimal[settings.CapacityFor(station)]);

        var completions = new decimal[queue.Count];

        for (var i = 0; i < queue.Count; i++)
        {
            var order = queue[i];
            var completion = 0m;

            var byStation = order.Items
                .Where(item => item.Station != PreparationStation.None)
                .GroupBy(item => item.Station);

            foreach (var group in byStation)
            {
                var work = group.Sum(item => WorkMinutes(item));

                if (order.PreparationStartedAt is { } startedAt)
                {
                    var elapsed = Math.Max(0m, (decimal)(now - startedAt).TotalMinutes);
                    work = Math.Max(work - elapsed, MinRemainingMinutes);
                }

                var stationServers = servers[group.Key];
                var next = Array.IndexOf(stationServers, stationServers.Min());

                stationServers[next] += work;
                completion = Math.Max(completion, stationServers[next]);
            }

            completions[i] = completion;
        }

        return completions;
    }

    private static decimal WorkMinutes(WorkItem item) =>
        item.PreparationMinutes * (1 + AdditionalUnitFactor * Math.Max(item.Quantity - 1, 0));

    private static decimal LoadFactor(StoreSettings settings) =>
    settings.BusyMode ? StoreSettings.BusyModeFactor : 1m;

    private static WaitEstimate ToEstimate(decimal minutes, int ordersAhead)
    {
        if (minutes <= 0)
        {
            return new WaitEstimate(0, 0, ordersAhead);
        }

        var min = (int)(Math.Floor(minutes / RoundingStepMinutes) * RoundingStepMinutes);
        var max = (int)(Math.Ceiling(minutes * UpperRangeFactor / RoundingStepMinutes) * RoundingStepMinutes);

        return new WaitEstimate(min, Math.Max(max, min + RoundingStepMinutes), ordersAhead);
    }
}