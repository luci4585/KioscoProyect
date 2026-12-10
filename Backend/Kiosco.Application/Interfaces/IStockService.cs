using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IStockService
{
    Task<IEnumerable<StockDto>> GetAllAsync();
    Task<StockDto?> GetByProductoAsync(int productoId);

    /// <summary>Stocks con cantidad igual o inferior al mínimo (RF-026 — alertas).</summary>
    Task<IEnumerable<StockDto>> GetAlertasAsync();

    /// <summary>
    /// Registra un ingreso y actualiza la cantidad disponible (RF-022),
    /// dejando constancia en el historial de movimientos de stock.
    /// </summary>
    /// <param name="usuarioId">Responsable, cuando el flujo lo conoce.</param>
    Task<StockDto> IngresarAsync(int productoId, int cantidad, int? usuarioId = null);

    /// <summary>
    /// Registra un egreso y actualiza la cantidad disponible (RF-023),
    /// dejando constancia en el historial de movimientos de stock.
    /// Lanza BusinessRuleException si supera el stock disponible (RF-077).
    /// </summary>
    /// <param name="usuarioId">Responsable, cuando el flujo lo conoce.</param>
    Task<StockDto> EgresarAsync(int productoId, int cantidad, int? usuarioId = null);

    /// <summary>Historial de movimientos de stock de un producto.</summary>
    Task<IEnumerable<MovimientoStockDto>> GetMovimientosAsync(int productoId);
}
