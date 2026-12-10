using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class UsuarioService : IUsuarioService
{
    private readonly IUsuarioRepository _repository;
    private readonly IRolRepository _rolRepository;
    private readonly IFirebaseUserVerifier? _firebaseVerifier;

    public UsuarioService(
        IUsuarioRepository repository,
        IRolRepository rolRepository,
        IFirebaseUserVerifier? firebaseVerifier = null)
    {
        _repository = repository;
        _rolRepository = rolRepository;
        _firebaseVerifier = firebaseVerifier;
    }

    // Alta administrativa: el UID se verifica contra Firebase y el rol siempre
    // es Empleado (nunca Administrador). Sin SQL directo y sin tocar otros usuarios.
    public async Task<UsuarioDto> CreateFromFirebaseAsync(UsuarioFirebaseCreateDto dto)
    {
        if (_firebaseVerifier == null)
            throw new BusinessRuleException("La verificación de Firebase no está disponible.");

        var identidad = await _firebaseVerifier.GetAsync(dto.FirebaseUid)
            ?? throw new BusinessRuleException("El UID no existe en Firebase.");
        if (!string.Equals(identidad.Email, dto.Email, StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("El UID de Firebase no corresponde al correo indicado.");

        var email = dto.Email.Trim();
        var uid = dto.FirebaseUid.Trim();
        if (await _repository.GetByFirebaseUidAsync(uid) != null)
            throw new BusinessRuleException("El UID ya está vinculado a un usuario interno.");
        if (await _repository.GetByEmailAsync(email) != null)
            throw new BusinessRuleException("Ya existe un usuario interno con ese correo.");

        var local = email.Split('@')[0];
        var nombreUsuario = string.IsNullOrWhiteSpace(dto.NombreUsuario) ? local : dto.NombreUsuario.Trim();
        if (await _repository.GetByNombreUsuarioAsync(nombreUsuario) != null)
            throw new BusinessRuleException("El nombre de usuario ya está en uso.");

        var rol = await _rolRepository.GetByNombreAsync("Empleado")
            ?? throw new BusinessRuleException("No existe el rol Empleado.");

        var nombre = identidad.Nombre?.Trim();
        var apellido = identidad.Apellido?.Trim();
        if (string.IsNullOrWhiteSpace(nombre))
        {
            var partes = (identidad.Nombre ?? local).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            nombre = partes.Length > 0 ? partes[0] : local;
            apellido = partes.Length > 1 ? partes[1] : local;
        }
        if (string.IsNullOrWhiteSpace(apellido)) apellido = local;

        var usuario = new Usuario
        {
            Nombre = nombre,
            Apellido = apellido,
            NombreUsuario = nombreUsuario,
            Email = email,
            FirebaseUid = uid,
            RolId = rol.Id,
            Rol = rol
        };

        var created = await _repository.CreateAsync(usuario);
        created.Rol = rol;
        return created.ToDto();
    }

    public async Task<IEnumerable<UsuarioDto>> GetAllAsync(bool incluirInactivos = false)
    {
        var usuarios = incluirInactivos
            ? await _repository.GetAllIncludingInactiveAsync()
            : await _repository.GetAllAsync();
        return usuarios.Select(u => u.ToDto());
    }

    public async Task<IReadOnlyCollection<string>> GetPermisosByFirebaseUidAsync(string firebaseUid)
    {
        var usuario = await _repository.GetWithPermissionsAsync(firebaseUid);
        if (usuario == null || !usuario.Activo || usuario.Rol == null || !usuario.Rol.Activo)
            return Array.Empty<string>();

        return usuario.Rol.RolPermisos?
                .Where(rp => rp.Permiso != null && rp.Permiso.Activo)
                .Select(rp => rp.Permiso!.Codigo)
                .ToList()
            ?? (IReadOnlyCollection<string>)Array.Empty<string>();
    }

    public async Task<IEnumerable<RolDto>> GetRolesAsync()
    {
        var roles = await _rolRepository.GetAllAsync();
        return roles.Select(r => new RolDto
        {
            Id = r.Id,
            Nombre = r.Nombre,
            Descripcion = r.Descripcion ?? string.Empty
        });
    }

    public async Task<UsuarioDto?> GetByIdAsync(int id)
    {
        var usuario = await _repository.GetByIdAsync(id);
        return usuario?.ToDto();
    }

    public async Task<UsuarioDto?> GetByFirebaseUidAsync(string firebaseUid)
    {
        var usuario = await _repository.GetByFirebaseUidAsync(firebaseUid);
        return usuario?.ToDto();
    }

    public async Task<UsuarioDto> CreateAsync(UsuarioCreateDto dto)
    {
        var existing = await _repository.GetByEmailAsync(dto.Email);
        if (existing != null)
            throw new BusinessRuleException($"Ya existe un usuario con el email '{dto.Email}'.");

        if (!await _rolRepository.ExistsAsync(dto.RolId))
            throw new EntityNotFoundException(nameof(Rol), dto.RolId);

        var usuario = new Usuario
        {
            Nombre = dto.Nombre,
            Apellido = dto.Apellido,
            NombreUsuario = dto.NombreUsuario,
            Email = dto.Email,
            FirebaseUid = dto.FirebaseUid,
            RolId = dto.RolId
        };

        var created = await _repository.CreateAsync(usuario);
        return created.ToDto();
    }

    /// <summary>Modificación de datos del usuario (RF-004).</summary>
    public async Task<UsuarioDto> UpdateAsync(int id, UsuarioUpdateDto dto)
    {
        var usuario = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Usuario), id);

        var emailExistente = await _repository.GetByEmailAsync(dto.Email);
        if (emailExistente != null && emailExistente.Id != id)
            throw new BusinessRuleException($"Ya existe un usuario con el email '{dto.Email}'.");

        var nombreUsuarioExistente = await _repository.GetByNombreUsuarioAsync(dto.NombreUsuario);
        if (nombreUsuarioExistente != null && nombreUsuarioExistente.Id != id)
            throw new BusinessRuleException($"Ya existe un usuario con el nombre de usuario '{dto.NombreUsuario}'.");

        usuario.Nombre = dto.Nombre;
        usuario.Apellido = dto.Apellido;
        usuario.NombreUsuario = dto.NombreUsuario;
        usuario.Email = dto.Email;

        await _repository.UpdateAsync(usuario);
        return usuario.ToDto();
    }

    /// <summary>Asignación de rol a un usuario (RF-006).</summary>
    public async Task<UsuarioDto> UpdateRolAsync(int id, UsuarioRolUpdateDto dto)
    {
        var usuario = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Usuario), id);

        var rol = await _rolRepository.GetByIdAsync(dto.RolId)
            ?? throw new EntityNotFoundException(nameof(Rol), dto.RolId);

        usuario.RolId = rol.Id;
        usuario.Rol = rol;

        await _repository.UpdateAsync(usuario);
        return usuario.ToDto();
    }

    /// <summary>Baja lógica del usuario (RF-005): nunca eliminación física.</summary>
    public async Task DeleteAsync(int id)
    {
        if (!await _repository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Usuario), id);

        await _repository.DeleteAsync(id);
    }

    /// <summary>
    /// Reactivación del usuario dado de baja: conserva el mismo registro, id,
    /// email, nombre de usuario, rol y datos; sólo vuelve a <c>Activo</c>.
    /// Idempotente: un usuario ya activo se devuelve sin cambios.
    /// </summary>
    public async Task<UsuarioDto> ActivarAsync(int id)
    {
        var usuario = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Usuario), id);

        if (!usuario.Activo)
        {
            usuario.Activo = true;
            await _repository.UpdateAsync(usuario);
        }

        return usuario.ToDto();
    }
}
