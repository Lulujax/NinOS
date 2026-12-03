using NinOS.Domain;

namespace NinOS.Tests.Dominio;

public class RelationAmountsTests
{
    private static nota_relacion[] sin_descuento(params decimal[] montos)
        => montos.Select(m => new nota_relacion(m, m)).ToArray();

    [Fact]
    public void feliz_dos_notas_y_un_abono_dan_monto_por_pagar_a_pro_venta_abonado_y_saldo()
    {
        var resumen = relation_amounts.calcular(sin_descuento(100m, 60m), new[] { 30m }, false, 0m);

        Assert.Equal(102m, resumen.monto_por_pagar);
        Assert.Equal(30m, resumen.abonado);
        Assert.Equal(72m, resumen.saldo);
        Assert.Equal("Pendiente", resumen.estado);
        Assert.Equal(2, resumen.notas_vigentes);
    }

    [Theory]
    [InlineData(1513.78, new[] { 325.92, 799.68, 192.00, 218.64, 605.76, 232.56 })]
    [InlineData(898.11, new[] { 510.72, 418.32, 233.04, 246.72 })]
    [InlineData(1071.61, new[] { 881.94, 174.72, 113.04, 211.38, 299.88 })]
    [InlineData(533.47, new[] { 253.92, 408.00, 174.90 })]
    [InlineData(817.67, new[] { 428.40, 274.08, 460.26, 119.88 })]
    public void feliz_relaciones_182_a_186_cuadran_con_el_excel_de_la_clienta(double esperado, double[] notas)
    {
        var montos = notas.Select(n => (decimal)n).ToArray();

        decimal monto = relation_amounts.monto_por_pagar(sin_descuento(montos));

        Assert.True((decimal)esperado == monto, $"Se esperaba {esperado} y salio {monto}");
    }

    [Fact]
    public void feliz_cobro_editado_cambia_el_monto_por_pagar_en_la_misma_diferencia()
    {
        decimal sin_editar = relation_amounts.monto_por_pagar(new[] { new nota_relacion(325.44m, 325.44m) });
        decimal con_descuento = relation_amounts.monto_por_pagar(new[] { new nota_relacion(292.90m, 325.44m) });

        Assert.Equal(32.54m, sin_editar - con_descuento);
    }

    [Fact]
    public void limite_sin_notas_vigentes_queda_pagada_con_monto_cero()
    {
        var resumen = relation_amounts.calcular(Array.Empty<nota_relacion>(), Array.Empty<decimal>(), false, 0m);

        Assert.Equal(0m, resumen.monto_por_pagar);
        Assert.Equal(0m, resumen.saldo);
        Assert.Equal("Pagada", resumen.estado);
    }

    [Fact]
    public void limite_abono_igual_al_monto_por_pagar_deja_saldo_cero_y_pagada()
    {
        var resumen = relation_amounts.calcular(sin_descuento(100m), new[] { 63.75m }, false, 0m);

        Assert.Equal(0m, resumen.saldo);
        Assert.Equal("Pagada", resumen.estado);
    }

    [Fact]
    public void limite_abono_mayor_al_monto_no_produce_saldo_negativo()
    {
        var resumen = relation_amounts.calcular(sin_descuento(100m), new[] { 150m }, false, 0m);

        Assert.Equal(0m, resumen.saldo);
        Assert.Equal(150m, resumen.abonado);
        Assert.Equal("Pagada", resumen.estado);
    }

    [Fact]
    public void limite_abonos_negativos_no_cuentan()
    {
        var resumen = relation_amounts.calcular(sin_descuento(100m), new[] { -20m, 10m }, false, 0m);

        Assert.Equal(10m, resumen.abonado);
        Assert.Equal(53.75m, resumen.saldo);
    }

    [Fact]
    public void limite_heredada_usa_el_saldo_cargado_y_no_le_resta_gastos_a_su_nota_de_relleno()
    {
        var resumen = relation_amounts.calcular(sin_descuento(313.24m), Array.Empty<decimal>(), true, 313.24m);

        Assert.Equal(313.24m, resumen.monto_por_pagar);
        Assert.Equal(313.24m, resumen.saldo);
        Assert.Equal("Pendiente", resumen.estado);
    }

    [Fact]
    public void limite_cobro_menor_que_los_gastos_da_cero_y_no_negativo()
    {
        decimal monto = relation_amounts.monto_por_pagar(new[] { new nota_relacion(10m, 100m) });

        Assert.Equal(0m, monto);
    }

    [Fact]
    public void error_monto_de_nota_negativo_se_rechaza()
    {
        Assert.ThrowsAny<ArgumentException>(() => relation_amounts.calcular(new[] { new nota_relacion(-1m, 0m) }, Array.Empty<decimal>(), false, 0m));
    }

    [Fact]
    public void error_monto_original_negativo_se_rechaza()
    {
        Assert.ThrowsAny<ArgumentException>(() => relation_amounts.monto_por_pagar(new[] { new nota_relacion(10m, -1m) }));
    }

    [Fact]
    public void error_saldo_heredado_negativo_se_rechaza()
    {
        Assert.ThrowsAny<ArgumentException>(() => relation_amounts.calcular(Array.Empty<nota_relacion>(), Array.Empty<decimal>(), true, -5m));
    }
}
