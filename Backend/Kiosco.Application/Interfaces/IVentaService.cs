using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IVentaService
{
    Task<IEnumerable<VentaDto>> GetAllAsync();
    Task<VentaDto?> GetByIdAsync(int id);
    Task<VentaDto> CreateAsync(VentaCreateDto dto, int usuarioId);
    Task AnularAsync(int id, int usuarioId);

    /// <summary>
    /// Reactiva una venta anulada: sólo vuelve a ponerla en vigencia. No
    /// toca stock, caja, importes ni detalles (no duplica operaciones).
    /// </summary>
    Task ReactivarAsync(int id);
}
