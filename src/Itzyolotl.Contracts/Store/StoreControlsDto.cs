namespace Itzyolotl.Contracts.Store;

public sealed record StoreControlsDto(bool OrdersPaused, bool BusyMode, bool AcceptOrdersWhenClosed);