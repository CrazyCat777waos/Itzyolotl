using Itzyolotl.Application.Abstractions;
using Itzyolotl.Contracts.Orders;
using Itzyolotl.Domain.Waiting;

using Microsoft.EntityFrameworkCore;

namespace Itzyolotl.Application.Orders;

public sealed class GetWaitQuoteHandler(IAppDbContext db, WaitEstimateService waitEstimates)
{
    /// <summary>Devuelve null si la consulta no es válida.</summary>
    public async Task<WaitEstimateDto?> HandleAsync(
        WaitQuoteRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Lines is null
            || request.Lines.Count == 0
            || request.Lines.Count > OrderLimits.MaxLines)
        {
            return null;
        }

        foreach (var line in request.Lines)
        {
            if (line is null || line.Quantity is < 1 or > OrderLimits.MaxQuantityPerLine)
            {
                return null;
            }
        }

        var productIds = request.Lines.Select(line => line.ProductId).Distinct().ToList();

        var products = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var items = new List<WorkItem>();

        foreach (var line in request.Lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product) || !product.IsAvailable)
            {
                return null;
            }

            items.Add(new WorkItem(product.Station, product.PreparationMinutes, line.Quantity));
        }

        return await waitEstimates.ForNewOrderAsync(items, cancellationToken);
    }
}