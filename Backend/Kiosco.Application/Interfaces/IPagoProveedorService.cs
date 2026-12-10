using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IPagoProveedorService
{
    /// <summary>Cuenta corriente del proveedor: compras, pagos y saldos.</summary>
    Task<CuentaCorrienteDto> GetCuentaCorrienteAsync(int proveedorId);

    /// <summary>
    /// Resumen de la cuenta de todos los proveedores (saldo pendiente, estado
    /// y última compra) en dos consultas agrupadas, con los mismos criterios
    /// que <see cref="GetCuentaCorrienteAsync"/>. Para el listado.
    /// </summary>
    Task<IEnumerable<ProveedorResumenCuentaDto>> GetResumenSaldosAsync();

    /// <summary>
    /// Registra un pago (atómico: pago + egreso de caja juntos). Requiere
    /// caja abierta. No toca stock.
    /// </summary>
    Task<PagoProveedorDto> RegistrarPagoAsync(int proveedorId, PagoProveedorCreateDto dto, int usuarioId);

    /// <summary>
    /// Aplica (concilia) un pago —total o repartido— contra compras del mismo
    /// proveedor. No genera movimientos de caja nuevos ni toca stock.
    /// </summary>
    Task<CuentaCorrienteDto> AplicarAsync(int pagoId, AplicarPagoCreateDto dto);

    /// <summary>
    /// Aplica automáticamente el resto sin aplicar del pago a las compras
    /// pendientes del proveedor, de la más antigua a la más reciente. El
    /// sobrante queda como crédito sin aplicar. Usa las mismas validaciones
    /// que la aplicación manual.
    /// </summary>
    Task<CuentaCorrienteDto> AplicarAutomaticaAsync(int pagoId);

    /// <summary>
    /// Reversión controlada de un pago (atómica): conserva el pago original y
    /// sus aplicaciones como historial, deja de computarlos en la cuenta
    /// corriente y compensa el egreso de caja con un ingreso identificado.
    /// No se puede revertir dos veces. Requiere caja abierta sólo cuando el
    /// pago tuvo egreso de caja.
    /// </summary>
    Task<PagoProveedorDto> RevertirAsync(int pagoId, string? motivo, int usuarioId);
}
