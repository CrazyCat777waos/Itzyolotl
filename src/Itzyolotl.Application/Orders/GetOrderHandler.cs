using Itzyolotl.Application.Abstractions;
using Itzyolotl.Contracts.Orders;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Application.Orders;

public sealed class GetOrderHandler(IAppDbContext db, WaitEstimateService waitEstimates)
{
    public async Task<OrderDto?> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.IdempotencyKey == id, cancellationToken);

        if (order is null)
        {
            return null;
        }

        var wait = await waitEstimates.ForOrderAsync(order, cancellationToken);

        return order.ToDto() with { Wait = wait };
    }
}