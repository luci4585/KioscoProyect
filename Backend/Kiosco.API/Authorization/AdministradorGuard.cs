using System.Security.Claims;
using Kiosco.Application.Interfaces;

namespace Kiosco.API.Authorization;

/// <summary>
/// Verificación puntual de "sólo Administrador" apoyada en el usuario interno
/// (uid de Firebase → Usuario → Rol), no en claims de rol del token ni en la UI.
/// Se usa para operaciones que no deben compartirse con otros roles aunque
/// éstos tengan permisos de escritura afines (anulación de compras y
/// reactivación de productos/proveedores).
/// </summary>
public static class AdministradorGuard
{
    public static async Task<bool> EsAdministradorAsync(
        IUsuarioService usuarioService, ClaimsPrincipal principal)
    {
        var uid = principal.FindFirst("firebase_uid")?.Value;
        if (string.IsNullOrEmpty(uid))
            return false;

        var usuario = await usuarioService.GetByFirebaseUidAsync(uid);
        return usuario is { Activo: true } && usuario.RolNombre == "Administrador";
    }
}
