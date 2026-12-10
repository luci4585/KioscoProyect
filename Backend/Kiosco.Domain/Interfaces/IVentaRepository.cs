using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface IVentaRepository : IGenericRepository<Venta>
{
    Task<IEnumerable<Venta>> GetByFechaAsync(DateTime fecha);
    Task<IEnumerable<Venta>> GetByRangoFechasAsync(DateTime desde, DateTime hasta);

    /// <summary>
    /// Ventas del período con detalles y productos (RF-059, RF-063, RF-065):
    /// necesario para costo de lo vendido y rankings.
    /// </summary>
    Task<IEnumerable<Venta>> GetByRangoFechasConDetallesAsync(DateTime desde, DateTime hasta);

    Task<Venta?> GetWithDetailsAsync(int id);

    /// <summary>
    /// Alta atómica: venta + detalles + descuento de stock + movimiento de caja.
    /// Con transacción y bloqueo de stocks en proveedores relacionales;
    /// REQUISITO: los Saqueos insuficientes se rechazan sin dejar registros.
    /// </summary>
    Task<Venta> CrearConEfectosAsync(
        Venta venta,
        IReadOnlyDictionary<int, int> decrementos,
        MovimientoCaja? movimiento);

    /// <summary>
    /// Anulación atómica e idempotente: marca la venta, revierte stock y crea
    /// el egreso compensador como UNA sola operación. Bloquea la venta con
    /// FOR UPDATE para que dos solicitudes simultáneas no dupliquen efectos.
    /// </summary>
    Task AnularConEfectosAsync(
        int ventaId,
        int usuarioId,
        IReadOnlyDictionary<int, int> incrementos,
        int? cajaId,
        decimal montoCompensatorio);
}
