using FluentValidation;
using Kiosco.API.Authorization;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kiosco.API.Controllers;

/// <summary>
/// Conciliación de pagos de proveedor contra compras (total o reparto entre
/// varias compras). No genera movimientos de caja nuevos — el egreso ya se
/// creó al registrar el pago — y no toca stock.
/// </summary>
[ApiController]
[Route("api/PagosProveedor")]
[Authorize]
public class PagosProveedorController : ControllerBase
{
    private readonly IPagoProveedorService _pagoService;
    private readonly IUsuarioService _usuarioService;
    private readonly IValidator<AplicarPagoCreateDto> _aplicarValidator;
    private readonly IValidator<RevertirPagoCreateDto> _revertirValidator;

    public PagosProveedorController(
        IPagoProveedorService pagoService,
        IUsuarioService usuarioService,
        IValidator<AplicarPagoCreateDto> aplicarValidator,
        IValidator<RevertirPagoCreateDto> revertirValidator)
    {
        _pagoService = pagoService;
        _usuarioService = usuarioService;
        _aplicarValidator = aplicarValidator;
        _revertirValidator = revertirValidator;
    }

    /// <summary>
    /// Aplica el pago a una o varias compras del mismo proveedor. Validaciones:
    /// no superar el resto sin aplicar del pago ni el total de cada compra.
    /// </summary>
    [HttpPost("{id:int}/aplicar")]
    [RequirePermission("caja.movimientos")]
    public async Task<ActionResult<CuentaCorrienteDto>> Aplicar(int id, AplicarPagoCreateDto dto)
    {
        var validation = await _aplicarValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        return Ok(await _pagoService.AplicarAsync(id, dto));
    }

    /// <summary>
    /// Aplicación automática: reparte el resto sin aplicar del pago entre las
    /// compras pendientes del proveedor de la más antigua a la más reciente y
    /// conserva el sobrante como crédito. Sin movimientos de caja nuevos.
    /// </summary>
    [HttpPost("{id:int}/aplicar-automatica")]
    [RequirePermission("caja.movimientos")]
    public async Task<ActionResult<CuentaCorrienteDto>> AplicarAutomatica(int id)
    {
        return Ok(await _pagoService.AplicarAutomaticaAsync(id));
    }

    /// <summary>
    /// Reversión controlada de un pago (sólo Administrador): conserva el pago
    /// original y sus aplicaciones como historial, deja de computarlos en la
    /// cuenta corriente y compensa el egreso de caja con un ingreso
    /// identificado. No se puede revertir dos veces; operación atómica.
    /// </summary>
    [HttpPost("{id:int}/revertir")]
    public async Task<ActionResult<PagoProveedorDto>> Revertir(
        int id, RevertirPagoCreateDto dto)
    {
        if (!await AdministradorGuard.EsAdministradorAsync(_usuarioService, User))
            return Forbid();

        var validation = await _revertirValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        if (usuario == null)
            return Unauthorized();

        return Ok(await _pagoService.RevertirAsync(id, dto.Motivo, usuario.Id));
    }

    private async Task<UsuarioDto?> ResolveUsuarioAsync()
    {
        var firebaseUid = User.FindFirst("firebase_uid")?.Value;
        return string.IsNullOrEmpty(firebaseUid)
            ? null
            : await _usuarioService.GetByFirebaseUidAsync(firebaseUid);
    }

    private static Dictionary<string, string[]> ToErrorDictionary(
        FluentValidation.Results.ValidationResult validation)
    {
        return validation.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).ToArray());
    }
}
