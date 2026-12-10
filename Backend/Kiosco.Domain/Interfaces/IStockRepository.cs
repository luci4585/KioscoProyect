using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface IStockRepository : IGenericRepository<Stock>
{
    Task<Stock?> GetByProductoAsync(int productoId);
    Task<bool> HayStockSuficienteAsync(int productoId, int cantidad);

    /// <summary>Stocks con cantidad igual o inferior al mínimo del producto (RF-026).</summary>
    Task<IEnumerable<Stock>> GetAlertasAsync();

    /// <summary>
    /// Historial de movimientos de un producto (más recientes primero), con
    /// el usuario responsable cuando existe.
    /// </summary>
    Task<IEnumerable<MovimientoStock>> GetMovimientosByProductoAsync(int productoId);

    /// <summary>
    /// Escribe la cantidad de stock Y su fila de historial en la misma
    /// operación (atómico): el historial nunca queda desfasado del stock.
    /// </summary>
    Task ActualizarConMovimientoAsync(Stock stock, MovimientoStock movimiento);

    /// <summary>
    /// Crea la fila de stock faltante junto con su movimiento de historial
    /// (atómico). Usado por los ajustes manuales cuando no existe fila.
    /// </summary>
    Task CrearConMovimientoAsync(Stock stock, MovimientoStock movimiento);
}
