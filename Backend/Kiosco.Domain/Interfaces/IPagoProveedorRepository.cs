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

    /// <summary>Pago existente por su clave de idempotencia (reintento del cliente).</summary>
    Task<PagoProveedor?> GetByClaveIdempotenciaAsync(string clave);

    /// <summary>Claves de aplicación ya persistidas, para ignorar reintentos.</summary>
    Task<List<string>> GetClavesAplicacionesExistentesAsync(IReadOnlyCollection<string> claves);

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

    /// <summary>
    /// Reversión controlada del pago: lo marca como revertido (conservando
    /// importe, referencia y aplicaciones) y, si corresponde, agrega el
    /// movimiento compensatorio en caja — todo en UNA operación, bajo la
    /// misma compuerta que el resto de las escrituras de caja. Si el pago ya
    /// estaba revertido lanza BusinessRuleException (nunca dos veces).
    /// </summary>
    Task<PagoProveedor> RevertirPagoAsync(int pagoId, string? motivo, MovimientoCaja? compensacion);
}
