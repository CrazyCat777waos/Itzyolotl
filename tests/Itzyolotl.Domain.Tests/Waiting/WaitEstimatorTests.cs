using Itzyolotl.Domain.Entities;
using Itzyolotl.Domain.Waiting;

namespace Itzyolotl.Domain.Tests.Waiting;

public class WaitEstimatorTests
{
    private static readonly DateTimeOffset Ahora =
        new(2026, 11, 28, 20, 0, 0, TimeSpan.FromHours(-6));

    private static readonly StoreSettings UnoPorEstacion = new(1, 1, 1);

    private static WorkItem Crepa(int minutos, int cantidad = 1) =>
        new(PreparationStation.Crepes, minutos, cantidad);

    private static WorkItem Cafe(int minutos, int cantidad = 1) =>
        new(PreparationStation.CoffeeAndPaninis, minutos, cantidad);

    private static WorkItem Frappe(int minutos, int cantidad = 1) =>
        new(PreparationStation.Back, minutos, cantidad);

    private static QueuedOrder Pagado(int minutosDesdeElPago, params WorkItem[] items) =>
        new(Ahora.AddMinutes(-minutosDesdeElPago), null, items);

    private static QueuedOrder EnPreparacion(
        int minutosDesdeElPago,
        int minutosDesdeElInicio,
        params WorkItem[] items) =>
        new(Ahora.AddMinutes(-minutosDesdeElPago), Ahora.AddMinutes(-minutosDesdeElInicio), items);

    [Fact]
    public void Cola_vacia_y_un_solo_producto_da_su_propio_tiempo()
    {
        var espera = WaitEstimator.ForNewOrder([], [Crepa(10)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(10, 15, 0), espera);
    }

    [Theory]
    [InlineData(3, 0, 5)]
    [InlineData(5, 5, 10)]
    [InlineData(10, 10, 15)]
    [InlineData(12, 10, 20)]
    [InlineData(20, 20, 30)]
    [InlineData(50, 50, 65)]
    public void El_rango_se_redondea_a_multiplos_de_cinco(int minutos, int minimo, int maximo)
    {
        var espera = WaitEstimator.ForNewOrder([], [Crepa(minutos)], UnoPorEstacion, Ahora);

        Assert.Equal(minimo, espera.MinMinutes);
        Assert.Equal(maximo, espera.MaxMinutes);
    }

    [Fact]
    public void Estaciones_distintas_trabajan_en_paralelo()
    {
        var espera = WaitEstimator.ForNewOrder([], [Crepa(10), Cafe(5)], UnoPorEstacion, Ahora);

        // Termina cuando termina la crepa (10), no a los 15 de sumar todo.
        Assert.Equal(new WaitEstimate(10, 15, 0), espera);
    }

    [Fact]
    public void Misma_estacion_suma_los_tiempos()
    {
        var espera = WaitEstimator.ForNewOrder([], [Crepa(10), Crepa(8)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(15, 25, 0), espera);
    }

    [Fact]
    public void Las_unidades_adicionales_cuentan_la_mitad()
    {
        // 4 min la primera + 2 min la segunda = 6 (si contaran completas serian 8).
        var espera = WaitEstimator.ForNewOrder([], [Cafe(4, cantidad: 2)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(5, 10, 0), espera);
    }

    [Fact]
    public void Un_frappe_no_espera_a_una_crepa_de_otro_pedido()
    {
        var cola = new[] { Pagado(5, Crepa(10), Cafe(5)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Frappe(6)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(5, 10, 1), espera);
    }

    [Fact]
    public void Misma_estacion_espera_al_pedido_anterior()
    {
        var cola = new[] { Pagado(5, Frappe(6)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Frappe(6)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(10, 20, 1), espera);
    }

    [Fact]
    public void Con_capacidad_dos_el_segundo_pedido_no_espera()
    {
        var cola = new[] { Pagado(5, Crepa(10)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Crepa(10)], new StoreSettings(2, 1, 1), Ahora);

        Assert.Equal(new WaitEstimate(10, 15, 1), espera);
    }

    [Fact]
    public void Con_capacidad_dos_el_tercer_pedido_si_espera()
    {
        var cola = new[] { Pagado(6, Crepa(10)), Pagado(5, Crepa(10)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Crepa(10)], new StoreSettings(2, 1, 1), Ahora);

        Assert.Equal(new WaitEstimate(20, 30, 2), espera);
    }

    [Fact]
    public void Un_pedido_en_preparacion_cuenta_solo_lo_que_le_falta()
    {
        // Crepa de 10 min iniciada hace 3: faltan 7. Mas 8 de la nueva = 15.
        var cola = new[] { EnPreparacion(6, 3, Crepa(10)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Crepa(8)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(15, 20, 1), espera);
    }

    [Fact]
    public void Un_pedido_en_preparacion_pasado_de_tiempo_cuenta_el_minimo()
    {
        // Iniciada hace 30 min (mucho mas de lo previsto): cuenta 2 min, no negativo. 2 + 8 = 10.
        var cola = new[] { EnPreparacion(35, 30, Crepa(10)) };

        var espera = WaitEstimator.ForNewOrder(cola, [Crepa(8)], UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(10, 15, 1), espera);
    }

    [Fact]
    public void Los_pedidos_en_preparacion_se_atienden_antes_que_los_pagados()
    {
        var pagado = Pagado(10, Crepa(10));
        var enPreparacion = EnPreparacion(8, 1, Crepa(10)); // faltan 9

        var espera = WaitEstimator.ForQueuedOrder(
            [pagado, enPreparacion], pagado, UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(15, 25, 1), espera);
    }

    [Fact]
    public void Los_pedidos_pagados_se_atienden_en_orden_de_pago()
    {
        var primero = Pagado(10, Frappe(6));
        var segundo = Pagado(5, Frappe(6));
        QueuedOrder[] cola = [segundo, primero]; // en desorden a proposito

        Assert.Equal(
            new WaitEstimate(5, 10, 0),
            WaitEstimator.ForQueuedOrder(cola, primero, UnoPorEstacion, Ahora));

        Assert.Equal(
            new WaitEstimate(10, 20, 1),
            WaitEstimator.ForQueuedOrder(cola, segundo, UnoPorEstacion, Ahora));
    }

    [Fact]
    public void Un_pedido_solo_de_productos_sin_preparacion_no_espera()
    {
        var cola = new[] { Pagado(5, Crepa(10)) };
        WorkItem[] refrescos = [new(PreparationStation.None, 0, 2)];

        var espera = WaitEstimator.ForNewOrder(cola, refrescos, UnoPorEstacion, Ahora);

        Assert.Equal(new WaitEstimate(0, 0, 1), espera);
    }

    [Fact]
    public void Consultar_un_pedido_que_no_esta_en_la_cola_lanza_excepcion()
    {
        Assert.Throws<ArgumentException>(() => WaitEstimator.ForQueuedOrder(
            [Pagado(5, Crepa(10))],
            Pagado(3, Crepa(5)),
            UnoPorEstacion,
            Ahora));
    }

    [Fact]
    public void QueuedOrder_From_copia_el_pago_y_las_lineas()
    {
        var linea = new OrderLine(1, "Capuchino", 45m, 2, PreparationStation.CoffeeAndPaninis, 4);
        var pedido = new Order(Guid.NewGuid(), "Ana", ServiceType.DineIn, [linea], Ahora);
        pedido.MarkPaid(Ahora.AddMinutes(1));

        var enCola = QueuedOrder.From(pedido);

        Assert.Equal(Ahora.AddMinutes(1), enCola.PaidAt);
        Assert.Null(enCola.PreparationStartedAt);
        Assert.Equal(new WorkItem(PreparationStation.CoffeeAndPaninis, 4, 2), Assert.Single(enCola.Items));
    }

    [Fact]
    public void QueuedOrder_From_con_un_pedido_sin_pagar_lanza_excepcion()
    {
        var linea = new OrderLine(1, "Capuchino", 45m, 1, PreparationStation.CoffeeAndPaninis, 4);
        var pedido = new Order(Guid.NewGuid(), "Ana", ServiceType.DineIn, [linea], Ahora);

        Assert.Throws<InvalidOperationException>(() => QueuedOrder.From(pedido));
    }
    private static StoreSettings Ocupado()
    {
        var settings = new StoreSettings(1, 1, 1);
        settings.SetBusyMode(true);

        return settings;
    }

    [Fact]
    public void El_modo_ocupado_sube_el_estimado_un_treinta_por_ciento()
    {
        // 10 min * 1.3 = 13: de 10 a 20 (sin modo ocupado serian 10-15).
        var espera = WaitEstimator.ForNewOrder([], [Crepa(10)], Ocupado(), Ahora);

        Assert.Equal(new WaitEstimate(10, 20, 0), espera);
    }

    [Fact]
    public void El_modo_ocupado_no_inventa_espera_donde_no_hay()
    {
        WorkItem[] refrescos = [new(PreparationStation.None, 0, 2)];

        var espera = WaitEstimator.ForNewOrder([], refrescos, Ocupado(), Ahora);

        Assert.Equal(new WaitEstimate(0, 0, 0), espera);
    }
}