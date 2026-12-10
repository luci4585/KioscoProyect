namespace Kiosco.Domain.Entities;

/// <summary>
/// Aplicación (conciliación) de un <see cref="PagoProveedor"/> contra una
/// compra concreta. Un pago puede repartirse entre varias compras y toda la
/// parte no aplicada queda como crédito sin aplicar.
/// </summary>
public class PagoProveedorAplicacion
{
    public int Id { get; set; }

    public int PagoProveedorId { get; set; }
    public PagoProveedor PagoProveedor { get; set; } = null!;

    public int IngresoMercaderiaId { get; set; }
    public IngresoMercaderia IngresoMercaderia { get; set; } = null!;

    /// <summary>Monto aplicado a esa compra. Siempre mayor a cero.</summary>
    public decimal Monto { get; set; }

    /// <summary>Fecha en que se aplicó (no es la fecha del pago).</summary>
    public DateTime Fecha { get; set; }

    /// <summary>
    /// Clave de idempotencia de la petición de aplicación (generada por el
    /// cliente). Un reintento con la misma clave no crea una segunda fila;
    /// aplicaciones parciales legítimas usan claves distintas, por lo que no
    /// se bloquean por repetir monto.
    /// </summary>
    public string? IdempotenciaClave { get; set; }
}
