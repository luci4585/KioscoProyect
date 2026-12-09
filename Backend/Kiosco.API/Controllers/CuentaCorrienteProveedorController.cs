using FluentValidation;
using Kiosco.API.Authorization;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kiosco.API.Controllers;

/// <summary>
/// Cuenta corriente de proveedores: consulta del estado y registro de pagos.
/// Todas las operaciones exigen <c>caja.movimientos</c> (RF-052): un pago
/// siempre sale de caja. No toca stock.
/// </summary>
[ApiController]
[Route("api/Proveedores")]
[Authorize]
public class CuentaCorrienteProveedorController : ControllerBase
{
    private readonly IPagoProveedorService _pagoService;
    private readonly IUsuarioService _usuarioService;
    private readonly IValidator<PagoProveedorCreateDto> _createValidator;

    public CuentaCorrienteProveedorController(
        IPagoProveedorService pagoService,
        IUsuarioService usuarioService,
        IValidator<PagoProveedorCreateDto> createValidator)
    {
        _pagoService = pagoService;
        _usuarioService = usuarioService;
        _createValidator = createValidator;
    }

    /// <summary>
    /// Compras, pagos, saldo confirmado, histórico no conciliado y crédito
    /// sin aplicar del proveedor.
    /// </summary>
    [HttpGet("{id:int}/cuenta-corriente")]
    [RequirePermission("caja.movimientos")]
    public async Task<ActionResult<CuentaCorrienteDto>> GetCuentaCorriente(int id)
    {
        return Ok(await _pagoService.GetCuentaCorrienteAsync(id));
    }

    /// <summary>
    /// Registra un pago: crea el pago y su egreso de caja en la misma
    /// operación (atómico). Requiere caja abierta. No modifica stock.
    /// </summary>
    [HttpPost("{id:int}/pagos")]
    [RequirePermission("caja.movimientos")]
    public async Task<ActionResult<PagoProveedorDto>> RegistrarPago(int id, PagoProveedorCreateDto dto)
    {
        var validation = await _createValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        if (usuario == null)
            return Unauthorized();

        var pago = await _pagoService.RegistrarPagoAsync(id, dto, usuario.Id);
        return CreatedAtAction(nameof(GetCuentaCorriente), new { id }, pago);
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
