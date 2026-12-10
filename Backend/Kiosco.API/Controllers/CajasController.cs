using FluentValidation;
using Kiosco.API.Authorization;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kiosco.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CajasController : ControllerBase
{
    private readonly ICajaService _cajaService;
    private readonly IValidator<CajaAperturaDto> _aperturaValidator;
    private readonly IValidator<CajaCierreDto> _cierreValidator;
    private readonly IValidator<MovimientoCajaCreateDto> _movimientoValidator;
    private readonly IUsuarioService _usuarioService;

    public CajasController(
        ICajaService cajaService,
        IValidator<CajaAperturaDto> aperturaValidator,
        IValidator<CajaCierreDto> cierreValidator,
        IValidator<MovimientoCajaCreateDto> movimientoValidator,
        IUsuarioService usuarioService)
    {
        _cajaService = cajaService;
        _aperturaValidator = aperturaValidator;
        _cierreValidator = cierreValidator;
        _movimientoValidator = movimientoValidator;
        _usuarioService = usuarioService;
    }

    // ── Consulta (RF-054, RF-055, RF-058): solo autenticación ──────────────

    /// <summary>Historial de cajas: aperturas y cierres anteriores (RF-058).</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CajaDto>>> GetCajas()
    {
        return Ok(await _cajaService.GetAllAsync());
    }

    /// <summary>
    /// Caja abierta con su resumen: monto inicial, ingresos, egresos y saldo
    /// (RF-055). Devuelve 200 con body null si no hay caja abierta (un 204
    /// rompería la lectura JSON del frontend).
    /// </summary>
    [HttpGet("abierta")]
    public async Task<ActionResult<CajaDto>> GetCajaAbierta()
    {
        var caja = await _cajaService.GetCajaAbiertaAsync();
        return new JsonResult(caja) { StatusCode = 200 };
    }

    /// <summary>Detalle de una caja con sus movimientos (RF-054, RF-058).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CajaDto>> GetCaja(int id)
    {
        var caja = await _cajaService.GetWithDetailsAsync(id);
        if (caja == null)
            return NotFound();

        return Ok(caja);
    }

    // ── Escritura: permisos sembrados (RF-007, RNF-034) ────────────────────

    /// <summary>Apertura de caja con monto inicial (RF-051).</summary>
    [HttpPost("abrir")]
    [RequirePermission("caja.abrir")]
    public async Task<ActionResult<CajaDto>> AbrirCaja(CajaAperturaDto dto)
    {
        var validation = await _aperturaValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        if (usuario == null)
            return Unauthorized();

        var caja = await _cajaService.AbrirAsync(dto, usuario.Id);
        return CreatedAtAction(nameof(GetCaja), new { id = caja.Id }, caja);
    }

    /// <summary>
    /// Cierre de caja: saldo del período y diferencia contra el monto
    /// informado (RF-056, RF-057).
    ///
    /// Regla de acceso: pueden cerrar quienes tienen <c>caja.cerrar</c> (el
    /// permiso dedicado) <b>o</b> <c>caja.abrir</c> — es decir, Administrador
    /// y Operador por el primero, y Empleado (y cualquier rol con apertura)
    /// por el segundo: quien puede abrir una caja también puede cerrarla.
    /// Los movimientos de caja aceptan caja.movimientos o caja.abrir (misma
    /// regla que este cierre).
    /// </summary>
    [HttpPost("{id:int}/cerrar")]
    [Authorize]
    public async Task<ActionResult<CajaDto>> CerrarCaja(int id, CajaCierreDto dto)
    {
        var validation = await _cierreValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        if (usuario == null)
            return Unauthorized();

        if (!await PuedeCerrarCajaAsync())
            return Forbid();

        return Ok(await _cajaService.CerrarAsync(id, dto, usuario.Id));
    }

    /// <summary>
    /// Registro de movimientos de caja: ingresos y egresos (RF-052).
    ///
    /// Regla de acceso: pueden registrar quienes tienen <c>caja.movimientos</c>
    /// (Administrador y Operador, como hasta ahora) <b>o</b> <c>caja.abrir</c>
    /// — con el segundo código el rol Empleado también puede registrar
    /// ingresos y egresos. La comprobación es en el action, con el mismo
    /// criterio que el cierre.
    /// </summary>
    [HttpPost("{id:int}/movimientos")]
    [Authorize]
    public async Task<ActionResult<MovimientoCajaDto>> RegistrarMovimiento(int id, MovimientoCajaCreateDto dto)
    {
        var validation = await _movimientoValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        if (usuario == null)
            return Unauthorized();

        if (!await PuedeRegistrarMovimientoAsync())
            return Forbid();

        return Ok(await _cajaService.RegistrarMovimientoAsync(id, dto, usuario.Id));
    }

    private async Task<UsuarioDto?> ResolveUsuarioAsync()
    {
        var firebaseUid = User.FindFirst("firebase_uid")?.Value;
        return string.IsNullOrEmpty(firebaseUid)
            ? null
            : await _usuarioService.GetByFirebaseUidAsync(firebaseUid);
    }

    /// <summary>
    /// Cierra caja quien tenga <c>caja.cerrar</c> o <c>caja.abrir</c>.
    /// Los permisos se leen del usuario interno activo (mismo criterio que el
    /// handler de permisos): sin usuario, sin rol activo o sin ninguno de los
    /// dos códigos → denegado.
    /// </summary>
    private async Task<bool> PuedeCerrarCajaAsync()
    {
        var firebaseUid = User.FindFirst("firebase_uid")?.Value;
        if (string.IsNullOrEmpty(firebaseUid))
            return false;

        var permisos = await _usuarioService.GetPermisosByFirebaseUidAsync(firebaseUid);
        return permisos.Contains("caja.cerrar") || permisos.Contains("caja.abrir");
    }

    /// <summary>
    /// Registra movimientos quien tenga <c>caja.movimientos</c> (la regla
    /// anterior, sin cambios) <b>o</b> <c>caja.abrir</c>: con este segundo
    /// código también puede el rol Empleado, que ya tiene apertura de caja.
    /// Los permisos se leen del usuario interno activo, con el mismo criterio
    /// que <see cref="PuedeCerrarCajaAsync"/>: sin usuario, sin rol activo o
    /// sin ninguno de los dos códigos → denegado (RF-005).
    /// </summary>
    private async Task<bool> PuedeRegistrarMovimientoAsync()
    {
        var firebaseUid = User.FindFirst("firebase_uid")?.Value;
        if (string.IsNullOrEmpty(firebaseUid))
            return false;

        var permisos = await _usuarioService.GetPermisosByFirebaseUidAsync(firebaseUid);
        return permisos.Contains("caja.movimientos") || permisos.Contains("caja.abrir");
    }

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.Results.ValidationResult validation)
    {
        return validation.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).ToArray());
    }
}
