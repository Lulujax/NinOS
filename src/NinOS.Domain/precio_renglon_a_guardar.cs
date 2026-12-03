using System;

namespace NinOS.Domain
{
    public static class precio_renglon_a_guardar
    {
        public const decimal TOLERANCIA_SUBTOTAL = 0.01m;

        public static decimal calcular(bool es_nota_promocion, int cantidad, decimal precio_lista, decimal precio_vendido, decimal subtotal)
        {
            if (cantidad <= 0)
                throw new ArgumentException("La cantidad del renglón debe ser mayor a 0.", nameof(cantidad));
            if (precio_lista < 0m)
                throw new ArgumentException("El precio de lista del renglón no puede ser negativo.", nameof(precio_lista));
            if (precio_vendido < 0m)
                throw new ArgumentException("El precio vendido del renglón no puede ser negativo.", nameof(precio_vendido));
            if (subtotal < 0m)
                throw new ArgumentException("El subtotal del renglón no puede ser negativo.", nameof(subtotal));

            if (es_nota_promocion) return precio_lista;

            if (Math.Abs(cantidad * precio_vendido - subtotal) > TOLERANCIA_SUBTOTAL)
                throw new InvalidOperationException("El subtotal del renglón no coincide con la cantidad por el precio vendido.");

            return precio_vendido;
        }
    }
}
