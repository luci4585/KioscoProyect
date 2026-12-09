using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IIngresoMercaderiaService
{
    Task<IEnumerable<IngresoMercaderiaDto>> GetAllAsync();
    Task<IngresoMercaderiaDto?> GetByIdAsync(int id);
    Task<IngresoMercaderiaDto> CreateAsync(IngresoMercaderiaCreateDto dto);

    /// <summary>
    /// Anula una compra conservando su registro: revierte el stock y hace
    /// que sus aplicaciones de pago dejen de computar en los saldos. La
    /// operación es atómica y definitiva (no se puede anular dos veces).
    /// </summary>
    Task<IngresoMercaderiaDto> AnularAsync(int id, string? motivo);
}
