using Itzyolotl.Contracts.Orders;
using Itzyolotl.Web.Customer.Services;

using Microsoft.AspNetCore.Components;

namespace Itzyolotl.Web.Customer.Pages;

public partial class ShoppingCart : IDisposable
{
    private static readonly TimeSpan WaitDebounce = TimeSpan.FromMilliseconds(400);

    [Inject]
    private CartState Cart { get; set; } = default!;

    [Inject]
    private OrdersApiClient OrdersApi { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private bool loaded;
    private bool sending;
    private string? error;
    private string customerName = string.Empty;
    private ServiceTypeDto serviceType = ServiceTypeDto.DineIn;
    private WaitEstimateDto? wait;
    private CancellationTokenSource? waitCts;

    protected override async Task OnInitializedAsync()
    {
        await Cart.EnsureLoadedAsync();

        customerName = Cart.CustomerName;
        serviceType = Cart.ServiceType;
        loaded = true;

        // Se suscribe despues de cargar, para no reaccionar al evento de la propia carga.
        Cart.Changed += OnCartChanged;

        await RefreshWaitAsync();
    }

    private void OnCartChanged() => _ = RefreshWaitAsync();

    private async Task RefreshWaitAsync()
    {
        // Cada cambio cancela la consulta pendiente. El token se guarda en una variable local
        // porque otra consulta puede reemplazar waitCts mientras esta espera.
        waitCts?.Cancel();
        waitCts = new CancellationTokenSource();
        var token = waitCts.Token;

        if (Cart.Items.Count == 0)
        {
            wait = null;
            await InvokeAsync(StateHasChanged);
            return;
        }

        try
        {
            await Task.Delay(WaitDebounce, token);

            var lines = Cart.Items
                .Select(item => new CreateOrderLineRequest(item.ProductId, item.Quantity, item.Note))
                .ToList();

            var estimate = await OrdersApi.GetWaitEstimateAsync(lines, token);

            if (token.IsCancellationRequested)
            {
                return;
            }

            wait = estimate;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (HttpRequestException)
        {
            // El estimado es opcional: sin conexion simplemente no se muestra.
            if (token.IsCancellationRequested)
            {
                return;
            }

            wait = null;
        }

        await InvokeAsync(StateHasChanged);
    }

    private Task OnNoteChanged(int productId, ChangeEventArgs e) =>
        Cart.SetNoteAsync(productId, e.Value?.ToString());

    private string OptionClass(ServiceTypeDto option) =>
        option == serviceType
            ? "rounded-xl border border-marca bg-marca/10 py-3 font-bold text-marca"
            : "rounded-xl border border-borde bg-superficie py-3 font-bold";

    private async Task SendAsync()
    {
        error = null;

        if (string.IsNullOrWhiteSpace(customerName))
        {
            error = "Escribe tu nombre para el pedido.";
            return;
        }

        sending = true;

        try
        {
            var request = await Cart.PrepareRequestAsync(customerName, serviceType);
            var result = await OrdersApi.CreateAsync(request);

            if (result.Order is null)
            {
                error = result.Error;
                return;
            }

            await Cart.CompleteOrderAsync(result.Order.Id);
            Navigation.NavigateTo($"/pedido/{result.Order.Id}");
        }
        catch (HttpRequestException)
        {
            error = "No se pudo enviar. Revisa tu conexión e inténtalo de nuevo: tu pedido no se duplicará.";
        }
        finally
        {
            sending = false;
        }
    }

    public void Dispose()
    {
        Cart.Changed -= OnCartChanged;
        waitCts?.Cancel();
        waitCts?.Dispose();
    }
}