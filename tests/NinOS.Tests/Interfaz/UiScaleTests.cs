using System;
using NinOS.UI.Common;
using Xunit;
using Xunit.Abstractions;

namespace NinOS.Tests.Interfaz
{
    public class UiScaleTests
    {
        private const double TOLERANCIA = 0.001;
        private readonly ITestOutputHelper _salida;

        public UiScaleTests(ITestOutputHelper salida)
        {
            _salida = salida;
        }

        private double ancho_logico(double dpi, int work_width_px, double factor)
        {
            double ancho = work_width_px / (dpi / 96.0) / factor;
            _salida.WriteLine($"dpi={dpi} area={work_width_px}px factor={factor:N4} ancho logico={ancho:N1}");
            return ancho;
        }

        [Fact]
        public void caso_feliz_monitor_de_la_clienta_1680_al_100_deja_1280_de_ancho()
        {
            double factor = UiScale.compute_factor(96, 1680, 1010);

            Assert.Equal(1680.0 / 1280.0, factor, 3);
            Assert.True(ancho_logico(96, 1680, factor) >= UiScale.MIN_LOGICAL_WIDTH - TOLERANCIA);
        }

        [Fact]
        public void caso_feliz_1920_al_100_agranda_a_150_y_conserva_1280()
        {
            double factor = UiScale.compute_factor(96, 1920, 1032);

            Assert.Equal(1.5, factor, 3);
            Assert.True(ancho_logico(96, 1920, factor) >= UiScale.MIN_LOGICAL_WIDTH - TOLERANCIA);
        }

        [Fact]
        public void caso_feliz_windows_al_150_no_cambia_nada()
        {
            double factor = UiScale.compute_factor(144, 1920, 1008);

            Assert.Equal(1.0, factor, 3);
        }

        [Theory]
        [InlineData(96, 1280, 680)]
        [InlineData(96, 1366, 728)]
        [InlineData(96, 1440, 860)]
        [InlineData(96, 1600, 860)]
        [InlineData(96, 1680, 1010)]
        [InlineData(96, 1920, 1032)]
        [InlineData(120, 1920, 1020)]
        [InlineData(144, 2560, 1400)]
        public void caso_limite_ninguna_pantalla_comun_queda_con_menos_de_1280_de_ancho(double dpi, int ancho_px, int alto_px)
        {
            double factor = UiScale.compute_factor(dpi, ancho_px, alto_px);
            double ancho = ancho_logico(dpi, ancho_px, factor);

            Assert.True(factor >= 1.0, $"El factor {factor} achica la interfaz");
            if (ancho_px / (dpi / 96.0) >= UiScale.MIN_LOGICAL_WIDTH)
            {
                Assert.True(ancho >= UiScale.MIN_LOGICAL_WIDTH - TOLERANCIA, $"Quedan {ancho:N1} px, menos de {UiScale.MIN_LOGICAL_WIDTH}");
            }
        }

        [Fact]
        public void caso_limite_pantalla_mas_chica_que_el_minimo_nunca_achica()
        {
            double factor = UiScale.compute_factor(96, 1024, 728);

            Assert.Equal(1.0, factor, 3);
        }

        [Theory]
        [InlineData(0, 1680, 1010)]
        [InlineData(-50, 1680, 1010)]
        public void caso_error_dpi_invalido_se_trata_como_100(double dpi_invalido, int ancho_px, int alto_px)
        {
            double factor = UiScale.compute_factor(dpi_invalido, ancho_px, alto_px);

            Assert.Equal(UiScale.compute_factor(96, ancho_px, alto_px), factor, 3);
        }

        [Fact]
        public void caso_error_area_de_trabajo_desconocida_no_revienta_y_no_pasa_del_150()
        {
            double factor = UiScale.compute_factor(96, 0, 0);

            Assert.Equal(1.5, factor, 3);
        }
    }
}
