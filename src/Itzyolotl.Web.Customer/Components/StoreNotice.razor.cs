using Itzyolotl.Contracts.Store;
using Itzyolotl.Web.Customer.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Itzyolotl.Web.Customer.Components;

public partial class StoreNotice : IDisposable
{
    private sealed record NoticeView(string Text, string CssClass);

    [Inject]
    private StoreStatusState State { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    // En el seguimiento de un pedido ya hecho, "no recibimos pedidos" solo confundiria.
    private bool IsTrackingPage =>
        Navigation.ToBaseRelativePath(Navigation.Uri)
            .StartsWith("pedido/", StringComparison.OrdinalIgnoreCase);

    private NoticeView? Notice
    {
        get
        {
            if (IsTrackingPage || State.Status is not { } status)
            {
                return null;
            }

            if (!status.AcceptingOrders)
            {
                return new NoticeView(
                    BlockedText(status),
                    "rounded-xl border border-marca bg-marca/10 p-4 text-sm");
            }

            return status.BusyMode
                ? new NoticeView(
                    "Hay mucha demanda en este momento: la espera puede ser mayor a lo normal.",
                    "rounded-xl border border-borde bg-superficie p-4 text-sm text-texto-suave")
                : null;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        State.Changed += OnChanged;
        Navigation.LocationChanged += OnLocationChanged;

        await State.EnsureStartedAsync();
    }

    private static string BlockedText(StoreStatusDto status) =>
        status.OrdersPaused
            ? "Por el momento no estamos recibiendo pedidos nuevos. Inténtalo de nuevo en unos minutos."
            : "El local está cerrado por el momento. Podrás pedir cuando abramos.";

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) =>
        _ = InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        State.Changed -= OnChanged;
        Navigation.LocationChanged -= OnLocationChanged;
    }
}