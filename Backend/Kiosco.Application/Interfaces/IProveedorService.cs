using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IProveedorService
{
    Task<IEnumerable<ProveedorDto>> GetAllAsync();
    Task<ProveedorDto?> GetByIdAsync(int id);
    /// <summary>Activo = null → todos; true (por defecto) → activos; false → dados de baja.</summary>
    Task<IEnumerable<ProveedorDto>> SearchAsync(string? razonSocial, string? cuit, bool? activo = null);
    Task<ProveedorDto> CreateAsync(ProveedorCreateDto dto);
    Task UpdateAsync(int id, ProveedorUpdateDto dto);
    Task DeleteAsync(int id);
    /// <summary>Reactiva el mismo registro (sólo Activo); conserva id, datos, relaciones e historial.</summary>
    Task<ProveedorDto> ReactivarAsync(int id);
}
