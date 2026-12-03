using NinOS.Domain;

namespace NinOS.Tests.Dominio;

public class PrecioRenglonAGuardarTests
{
    [Fact]
    public void feliz_precio_especial_se_guarda_el_precio_vendido()
    {
        decimal precio = precio_renglon_a_guardar.calcular(false, 12, 5.90m, 3.90m, 46.80m);

        Assert.Equal(3.90m, precio);
        Assert.Equal(46.80m, 12 * precio);
    }

    [Fact]
    public void feliz_sin_precio_especial_se_guarda_el_precio_de_lista()
    {
        Assert.Equal(5.90m, precio_renglon_a_guardar.calcular(false, 4, 5.90m, 5.90m, 23.60m));
    }

    [Fact]
    public void feliz_nota_de_promocion_conserva_el_precio_de_lista()
    {
        Assert.Equal(10m, precio_renglon_a_guardar.calcular(true, 3, 10m, 9m, 27m));
    }

    [Fact]
    public void limite_precio_especial_cero_se_guarda_cero()
    {
        Assert.Equal(0m, precio_renglon_a_guardar.calcular(false, 1, 5.90m, 0m, 0m));
    }

    [Fact]
    public void limite_diferencia_de_un_centimo_por_redondeo_se_acepta()
    {
        Assert.Equal(0.33m, precio_renglon_a_guardar.calcular(false, 3, 1m, 0.33m, 1.00m));
    }

    [Fact]
    public void error_cantidad_cero_se_rechaza()
    {
        Assert.Throws<ArgumentException>(() => precio_renglon_a_guardar.calcular(false, 0, 5.90m, 3.90m, 0m));
    }

    [Fact]
    public void error_precio_negativo_se_rechaza()
    {
        Assert.Throws<ArgumentException>(() => precio_renglon_a_guardar.calcular(false, 1, 5.90m, -1m, 0m));
    }

    [Fact]
    public void error_subtotal_que_no_cuadra_se_rechaza()
    {
        Assert.Throws<InvalidOperationException>(() => precio_renglon_a_guardar.calcular(false, 12, 5.90m, 3.90m, 70.80m));
    }
}
