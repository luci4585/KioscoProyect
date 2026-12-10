using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface IProveedorRepository : IGenericRepository<Proveedor>
{
    Task<Proveedor?> GetByCuitAsync(string cuit);
    /// <summary>Activo = null → todos; true (por defecto) → activos; false → dados de baja.</summary>
    Task<IEnumerable<Proveedor>> SearchAsync(string? razonSocial, string? cuit, bool? activo = null);
    /// <summary>Todos los proveedores, incluidos los dados de baja (saldos e historial).</summary>
    Task<IEnumerable<Proveedor>> GetAllIncludingInactiveAsync();
}
