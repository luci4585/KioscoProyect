using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kiosco.API.Controllers;

/// <summary>
/// Acceso privado: el backend solo reconoce UIDs de Firebase que ya existen
/// como usuario previamente autorizado en PostgreSQL. No hay aprovisionamiento
/// automático — un UID desconocido se rechaza sin crear registros.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AuthController : ControllerBase
{
    private readonly IUsuarioService _usuarioService;

    public AuthController(IUsuarioService usuarioService)
    {
        _usuarioService = usuarioService;
    }

    [HttpGet("me")]
    public async Task<ActionResult<AuthMeResponse>> GetMe()
    {
        var firebaseUid = User.FindFirst("firebase_uid")?.Value;
        if (string.IsNullOrEmpty(firebaseUid))
            return Unauthorized(new { message = "Token sin uid de Firebase" });

        var usuario = await _usuarioService.GetByFirebaseUidAsync(firebaseUid);

        if (usuario == null)
        {
            // Acceso privado (deny-by-default): el UID no está autorizado.
            // No se crea ningún usuario ni se asigna ningún rol.
            return Unauthorized(new
            {
                message = "Usuario no autorizado. Contacte al administrador."
            });
        }

        // RF-005: un usuario con baja lógica conserva su registro pero
        // no puede operar (RNF-026: el endpoint queda prohibido).
        if (!usuario.Activo)
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "El usuario se encuentra deshabilitado." });

        // Códigos de permiso del rol activo: el frontend los usa para mostrar
        // sólo las acciones que este usuario puede ejecutar (visibilidad =
        // autorización real del backend, no una copia de la matriz de roles).
        var permisos = await _usuarioService.GetPermisosByFirebaseUidAsync(firebaseUid)
            ?? Array.Empty<string>();

        return Ok(new AuthMeResponse
        {
            Id = usuario.Id,
            Nombre = usuario.Nombre,
            Apellido = usuario.Apellido,
            Email = usuario.Email,
            RolNombre = usuario.RolNombre,
            Permisos = permisos.ToList()
        });
    }
}

public class AuthMeResponse
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Apellido { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string RolNombre { get; set; } = string.Empty;

    /// <summary>Códigos de permiso activos del rol (p. ej. "ventas.anular").</summary>
    public List<string> Permisos { get; set; } = new();
}
