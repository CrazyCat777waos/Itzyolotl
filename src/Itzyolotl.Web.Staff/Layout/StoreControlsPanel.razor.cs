using Itzyolotl.Contracts.Store;
using Itzyolotl.Web.Staff.Services;

using Microsoft.AspNetCore.Components;

namespace Itzyolotl.Web.Staff.Layout;

public partial class StoreControlsPanel : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    private readonly CancellationTokenSource cts = new();
    private CancellationToken token;

    [Inject]
    private StaffApiClient Api { get; set; } = default!;

    [Inject]
    private StaffAccess Access { get; set; } = default!;

    private StoreControlsDto? controls;
    private bool busy;
    private string? error;

    protected override void OnInitialized() => token = cts.Token;

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();

        _ = RefreshLoopAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            controls = await Api.GetStoreControlsAsync(token);
            error = null;
        }
        catch (UnauthorizedAccessException)
        {
            await Access.SignOutAsync();
        }
        catch (HttpRequestException)
        {
            error = "Sin conexión con el servidor.";
        }
        catch (OperationCanceledException)
        {
            // El panel se cerro: es el final normal.
        }
    }

    private async Task RefreshLoopAsync()
    {
        using var timer = new PeriodicTimer(RefreshInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (busy)
                {
                    continue;
                }

                await LoadAsync();

                if (token.IsCancellationRequested)
                {
                    return;
                }

                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException)
        {
            // El panel se cerro: es el final normal del ciclo.
        }
    }

    private async Task ToggleAsync(Func<StoreControlsDto, StoreControlsDto> change)
    {
        if (controls is null || busy)
        {
            return;
        }

        busy = true;
        error = null;

        try
        {
            controls = await Api.SetStoreControlsAsync(change(controls), token);
        }
        catch (UnauthorizedAccessException)
        {
            await Access.SignOutAsync();
        }
        catch (HttpRequestException)
        {
            error = "No se pudo guardar. Revisa la conexión.";
        }
        catch (OperationCanceledException)
        {
            // El panel se cerro mientras se guardaba.
        }
        finally
        {
            busy = false;
        }
    }

    private Task TogglePausedAsync() =>
        ToggleAsync(current => current with { OrdersPaused = !current.OrdersPaused });

    private Task ToggleBusyAsync() =>
        ToggleAsync(current => current with { BusyMode = !current.BusyMode });

    private static string ToggleClass(bool active) =>
        active
            ? "rounded-full border border-marca bg-marca/10 px-4 py-1.5 text-sm font-bold uppercase text-marca"
            : "rounded-full border border-borde px-4 py-1.5 text-sm font-bold uppercase";
    private Task ToggleAcceptWhenClosedAsync() =>
    ToggleAsync(current => current with { AcceptOrdersWhenClosed = !current.AcceptOrdersWhenClosed });

    public void Dispose()
    {
        cts.Cancel();
        cts.Dispose();
    }
}