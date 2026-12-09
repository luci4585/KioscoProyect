using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface IPagoProveedorRepository : IGenericRepository<PagoProveedor>
{
    /// <summary>Pagos del proveedor con sus aplicaciones cargadas.</summary>
    Task<IEnumerable<PagoProveedor>> GetByProveedorAsync(int proveedorId);

    /// <summary>
    /// Todos los pagos con sus aplicaciones (una sola consulta). Permite
    /// calcular saldos de todos los proveedores sin hacer una consulta
    /// por cada uno.
    /// </summary>
    Task<IEnumerable<PagoProveedor>> GetAllWithAplicacionesAsync();

    Task<PagoProveedor?> GetWithAplicacionesAsync(int id);

    /// <summary>Duplicado: mismo proveedor, monto y referencia (referencia no vacía).</summary>
    Task<bool> ExistePagoConReferenciaAsync(int proveedorId, decimal monto, string referencia);

    /// <summary>
    /// Crea el pago y su egreso de caja en UNA SOLA operación (atómico):
    /// o se insertan ambos o no se inserta ninguno. Sólo para pagos de origen
    /// Sistema.
    /// </summary>
    Task<PagoProveedor> CreatePagoConMovimientoAsync(MovimientoCaja movimiento, PagoProveedor pago);

    /// <summary>
    /// Registra un pago de origen Histórico SIN movimiento de caja
    /// (<c>MovimientoCajaId</c> queda en null). Una sola operación.
    /// </summary>
    Task<PagoProveedor> CreatePagoHistoricoAsync(PagoProveedor pago);

    /// <summary>Registra las aplicaciones del pago en una sola operación.</summary>
    Task AddAplicacionesAsync(int pagoProveedorId, IEnumerable<PagoProveedorAplicacion> aplicaciones);
}
