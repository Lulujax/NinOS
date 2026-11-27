using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NinOS.Domain.ViewModels;
using NinOS.UI.Common;
using QuestPDF.Fluent;
using Xunit;
using Xunit.Abstractions;

namespace NinOS.Tests.Documentos
{
    public class NotaCondicionesGrandesPdfTests
    {
        private const string CONDICIONES_CONTADO = "DESCUENTO 10% . CONTADO\nSOLO CONTRA DESPACHO";
        private const string CONDICIONES_CONTADO_UNA_LINEA = "DESCUENTO 10% . CONTADO SOLO CONTRA DESPACHO";
        private const string CONDICIONES_PROMO = "DIAS CREDITO 21 DIAS SIN DESCUENTO";
        private const string CONDICIONES_LARGAS = "DESCUENTO 10% . CONTADO SOLO CONTRA DESPACHO . DIAS CREDITO 21 DIAS SIN DESCUENTO";
        private const int MAXIMO_RENGLONES = 20;

        private readonly ITestOutputHelper _salida;

        public NotaCondicionesGrandesPdfTests(ITestOutputHelper salida)
        {
            _salida = salida;
        }

        private static note_print_dto crear_nota_peor_caso(string tipo, string condiciones, int renglones)
        {
            List<note_detail_print_dto> detalle = Enumerable.Range(1, renglones)
                .Select(i => new note_detail_print_dto
                {
                    code = $"DEF300{i:00}",
                    name = $"AMPOLLA BIOTINA (FORTALECE LA FIBRAS CAPILARES) NRO {i}",
                    quantity = 24,
                    unit_price_usd = 1.57m,
                    discount_usd = 0.16m,
                    promo_price_usd = 1.57m,
                    subtotal_usd = 37.68m
                })
                .ToList();
            decimal total = detalle.Sum(d => d.subtotal_usd);

            note_print_dto nota = new note_print_dto
            {
                note_number = "000_022",
                company_name = NinOS.Domain.BrandHeader.Title,
                header_title = NinOS.Domain.BrandHeader.Title,
                document_label = tipo == "credito" ? "NOTA DE CREDITO" : (tipo == "pro_venta" ? "NOTA DE DESPACHO" : "NOTA DE ENTREGA"),
                is_pro_venta = tipo == "pro_venta",
                is_vesupronta = tipo == "vesupronta",
                is_promo = tipo == "promo",
                creation_date = new DateTime(2026, 11, 4, 10, 0, 0),
                due_date = new DateTime(2026, 11, 25),
                seller_name = "Vendedora de prueba",
                customer_code = "00303",
                customer_business_name = "CLIENTE DE PRUEBA CON RAZON SOCIAL MUY LARGA C.A.",
                customer_rif = "J-00000000-0",
                customer_phone = "0412-0000000",
                customer_contact = "CONTACTO DE PRUEBA",
                customer_delivery_address = "AVDA UNIVERSIDAD CASA NRO 100 ZONA CASCO CENTRAL DE NAGUANAGUA CARABOBO DIRECCION DE PRUEBA",
                fiscal_address = "AVDA UNIVERSIDAD CASA NRO 100 ZONA CASCO CENTRAL DE NAGUANAGUA CARABOBO DIRECCION DE PRUEBA",
                credit_days_text = "21 DIAS",
                conditions_text = condiciones,
                discount_conditions_text = "Descuento 10% SOLO\nCONTADO",
                gross_total_usd = total,
                discount_percentage = 10m,
                discount_amount = Math.Round(total * 0.10m, 2),
                discounted_total_usd = total - Math.Round(total * 0.10m, 2),
                total_amount_usd = total,
                promo_discount_percentage = tipo == "promo" ? 10m : null,
                details = detalle
            };
            return nota;
        }

        private int contar_paginas(byte[] pdf, string caso)
        {
            int paginas = Regex.Matches(Encoding.Latin1.GetString(pdf), @"/MediaBox").Count;
            _salida.WriteLine($"[{caso}] paginas generadas: {paginas}");
            return paginas;
        }

        [Theory]
        [InlineData("general", CONDICIONES_CONTADO, 2)]
        [InlineData("general", CONDICIONES_CONTADO_UNA_LINEA, 2)]
        [InlineData("promo", CONDICIONES_PROMO, 2)]
        [InlineData("pro_venta", CONDICIONES_CONTADO, 2)]
        [InlineData("vesupronta", CONDICIONES_CONTADO, 3)]
        [InlineData("credito", "DEVOLUCION DE MERCANCIA", 2)]
        public void caso_feliz_cada_tipo_con_20_productos_y_condiciones_grandes_queda_en_una_hoja_por_copia(string tipo, string condiciones, int hojas)
        {
            byte[] pdf = NotePdfGenerator.build_document(crear_nota_peor_caso(tipo, condiciones, MAXIMO_RENGLONES)).GeneratePdf();

            Assert.Equal(hojas, contar_paginas(pdf, $"{tipo} 20 productos"));
        }

        [Fact]
        public void caso_limite_condiciones_que_ocupan_dos_lineas_con_20_productos_no_pasan_de_hoja()
        {
            byte[] pdf = NotePdfGenerator.build_document(crear_nota_peor_caso("general", CONDICIONES_LARGAS, MAXIMO_RENGLONES)).GeneratePdf();

            Assert.Equal(2, contar_paginas(pdf, "condiciones largas 20 productos"));
        }

        [Fact]
        public void caso_limite_nota_de_entrega_con_devolucion_genera_cuatro_hojas()
        {
            note_print_dto entrega = crear_nota_peor_caso("general", CONDICIONES_CONTADO, MAXIMO_RENGLONES);
            note_print_dto credito = crear_nota_peor_caso("credito", "DEVOLUCION DE MERCANCIA", MAXIMO_RENGLONES);

            byte[] pdf = NotePdfGenerator.build_document(entrega, credito).GeneratePdf();

            Assert.Equal(4, contar_paginas(pdf, "entrega + devolucion"));
        }

        [Fact]
        public void caso_error_nota_sin_condiciones_sigue_generandose_en_una_hoja()
        {
            byte[] pdf = NotePdfGenerator.build_document(crear_nota_peor_caso("general", string.Empty, MAXIMO_RENGLONES)).GeneratePdf();

            Assert.Equal(2, contar_paginas(pdf, "sin condiciones"));
        }

        [Theory]
        [InlineData("general", 2)]
        [InlineData("promo", 2)]
        [InlineData("pro_venta", 2)]
        [InlineData("vesupronta", 3)]
        [InlineData("credito", 2)]
        public void caso_limite_nombres_de_hasta_64_caracteres_con_20_productos_no_pasan_de_hoja(string tipo, int hojas)
        {
            const string NOMBRE_BASE = "AMPOLLA KERATINA PLANCHADO EXPRESS FORTALECE LAS FIBRAS CAPILARES MAS LARGO";
            foreach (int largo in new[] { 30, 40, 45, 50, 55, 61, 64 })
            {
                note_print_dto nota = crear_nota_peor_caso(tipo, CONDICIONES_LARGAS, MAXIMO_RENGLONES);
                foreach (note_detail_print_dto renglon in nota.details) renglon.name = NOMBRE_BASE.Substring(0, largo);

                byte[] pdf = NotePdfGenerator.build_document(nota).GeneratePdf();

                Assert.Equal(hojas, contar_paginas(pdf, $"{tipo} nombres de {largo} caracteres"));
            }
        }

        [Fact]
        public void caso_limite_la_letra_de_condiciones_es_mayor_que_la_anterior()
        {
            Assert.True(NotePdfGenerator.CONDITIONS_FONT_SIZE > 10f);
        }
    }
}
