using Kiosco.Application.DTOs;

namespace Kiosco.Application.Interfaces;

public interface IUsuarioService
{
    /// <summary>Usuarios activos; con <paramref name="incluirInactivos"/> también los dados de baja.</summary>
    Task<IEnumerable<UsuarioDto>> GetAllAsync(bool incluirInactivos = false);
    Task<UsuarioDto?> GetByIdAsync(int id);
    Task<UsuarioDto?> GetByFirebaseUidAsync(string firebaseUid);

    /// <summary>
    /// Códigos de permiso activos del rol del usuario (para /api/auth/me y la
    /// visibilidad de acciones en el frontend). Vacío si el usuario, su rol o
    /// algún permiso no están activos.
    /// </summary>
    Task<IReadOnlyCollection<string>> GetPermisosByFirebaseUidAsync(string firebaseUid);

    /// <summary>Roles activos disponibles para asignar (gestión de usuarios).</summary>
    Task<IEnumerable<RolDto>> GetRolesAsync();

    Task<UsuarioDto> CreateAsync(UsuarioCreateDto dto);
    /// <summary>Alta administrativa verificando el UID contra Firebase; siempre crea rol Empleado.</summary>
    Task<UsuarioDto> CreateFromFirebaseAsync(UsuarioFirebaseCreateDto dto);
    Task<UsuarioDto> UpdateAsync(int id, UsuarioUpdateDto dto);
    Task<UsuarioDto> UpdateRolAsync(int id, UsuarioRolUpdateDto dto);

    /// <summary>Reactiva un usuario dado de baja (mismo registro; conserva rol y datos).</summary>
    Task<UsuarioDto> ActivarAsync(int id);

    Task DeleteAsync(int id);
}
