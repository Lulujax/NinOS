using System;
using System.Collections.Generic;
using System.Linq;

namespace NinOS.Domain
{
    public readonly record struct resumen_relacion(
        decimal monto_por_pagar,
        decimal abonado,
        decimal saldo,
        string estado,
        int notas_vigentes)
    {
        public bool esta_pagada => estado == ESTADO_PAGADA;

        public const string ESTADO_PAGADA = "Pagada";
        public const string ESTADO_PENDIENTE = "Pendiente";
    }

    public readonly record struct nota_relacion(decimal monto_a_cobrar, decimal monto_original);

    public static class relation_amounts
    {
        private const decimal TOLERANCIA_SALDO = 0.005m;

        public static decimal monto_por_pagar(IReadOnlyList<nota_relacion> notas_vigentes)
        {
            ArgumentNullException.ThrowIfNull(notas_vigentes);
            validar_notas(notas_vigentes);

            return liquidacion_pro_venta.monto_por_pagar(
                Money.round(notas_vigentes.Sum(n => n.monto_a_cobrar)),
                Money.round(notas_vigentes.Sum(n => n.monto_original)));
        }

        public static resumen_relacion calcular(
            IReadOnlyList<nota_relacion> notas_vigentes,
            IReadOnlyList<decimal> abonos,
            bool es_heredada,
            decimal saldo_heredado)
        {
            ArgumentNullException.ThrowIfNull(notas_vigentes);
            ArgumentNullException.ThrowIfNull(abonos);
            validar_notas(notas_vigentes);
            if (saldo_heredado < 0m)
                throw new ArgumentException("El saldo heredado no puede ser negativo.", nameof(saldo_heredado));

            decimal monto = es_heredada
                ? Money.round(saldo_heredado)
                : monto_por_pagar(notas_vigentes);

            decimal abonado = Money.round(abonos.Where(a => a > 0m).Sum());
            decimal saldo_bruto = RelationBalance.raw_balance(monto, abonado);
            decimal saldo = saldo_bruto < 0m ? 0m : saldo_bruto;

            bool sin_notas_por_cobrar = !es_heredada && notas_vigentes.Count == 0;
            bool pagada = sin_notas_por_cobrar || saldo <= TOLERANCIA_SALDO;

            string estado = pagada ? resumen_relacion.ESTADO_PAGADA : resumen_relacion.ESTADO_PENDIENTE;
            return new resumen_relacion(monto, abonado, saldo, estado, notas_vigentes.Count);
        }

        private static void validar_notas(IReadOnlyList<nota_relacion> notas_vigentes)
        {
            if (notas_vigentes.Any(n => n.monto_a_cobrar < 0m))
                throw new ArgumentException("El monto de una nota de la relacion no puede ser negativo.", nameof(notas_vigentes));
            if (notas_vigentes.Any(n => n.monto_original < 0m))
                throw new ArgumentException("El monto original de una nota de la relacion no puede ser negativo.", nameof(notas_vigentes));
        }
    }
}
