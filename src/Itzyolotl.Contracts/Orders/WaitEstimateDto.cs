namespace Itzyolotl.Contracts.Orders;

public sealed record WaitEstimateDto(int MinMinutes, int MaxMinutes, int OrdersAhead);


public sealed record WaitQuoteRequest(IReadOnlyList<CreateOrderLineRequest> Lines);