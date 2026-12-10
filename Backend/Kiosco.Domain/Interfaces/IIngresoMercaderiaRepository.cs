using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface IIngresoMercaderiaRepository : IGenericRepository<IngresoMercaderia>
{
    Task<IngresoMercaderia?> GetWithDetailsAsync(int id);
    Task<IEnumerable<IngresoMercaderia>> GetByProveedorAsync(int proveedorId);
    Task<IEnumerable<IngresoMercaderia>> GetByRangoFechasAsync(DateTime desde, DateTime hasta);

    /// <summary>
    /// Anula la compra y revierte su stock en UNA sola operación atómica,
    /// con bloqueo pesimista (FOR UPDATE) de la fila de la compra y de las
    /// filas de stock involucradas (ordenado por ProductoId para evitar
    /// interbloqueos).
    ///
    /// Lanza <c>EntityNotFoundException</c> si la compra no existe y
    /// <c>BusinessRuleException</c> si ya estaba anulada o si falta stock
    /// para revertir alguna cantidad — en cuyo caso NO se modifica nada.
    /// </summary>
    Task AnularConReversionAsync(
        int ingresoId, string? motivo, IReadOnlyDictionary<int, int> cantidadesARevertir);

    /// <summary>
    /// Alta atómica: compra + detalles + incrementos de stock en una sola
    /// transacción. La deuda del proveedor es derivada, no se persiste.
    /// </summary>
    Task<IngresoMercaderia> CrearConStockAsync(
        IngresoMercaderia ingreso, IReadOnlyDictionary<int, int> incrementos);
}
