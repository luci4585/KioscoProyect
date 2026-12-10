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
public class IngresosMercaderiaController : ControllerBase
{
    private readonly IIngresoMercaderiaService _ingresoService;
    private readonly IValidator<IngresoMercaderiaCreateDto> _createValidator;
    private readonly IValidator<AnularIngresoDto> _anularValidator;
    private readonly IUsuarioService _usuarioService;

    public IngresosMercaderiaController(
        IIngresoMercaderiaService ingresoService,
        IValidator<IngresoMercaderiaCreateDto> createValidator,
        IValidator<AnularIngresoDto> anularValidator,
        IUsuarioService usuarioService)
    {
        _ingresoService = ingresoService;
        _createValidator = createValidator;
        _anularValidator = anularValidator;
        _usuarioService = usuarioService;
    }

    // Consulta: accesible a cualquier usuario interno autenticado.

    /// <summary>Lista de ingresos registrados, ordenada por fecha descendente.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<IngresoMercaderiaDto>>> GetIngresos()
    {
        return Ok(await _ingresoService.GetAllAsync());
    }

    /// <summary>Ingreso con sus detalles (productos, cantidades y costos).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<IngresoMercaderiaDto>> GetIngreso(int id)
    {
        var ingreso = await _ingresoService.GetByIdAsync(id);
        if (ingreso == null)
            return NotFound();

        return Ok(ingreso);
    }

    // Alta: usa "productos.consultar" (RF-007, RNF-034), permiso que ya poseen
    // Administrador, Operador Administrativo y Empleado. Así el Empleado puede
    // registrar compras sin recibir "stock.gestionar" (que sigue protegiendo
    // los movimientos manuales de stock). Sin permisos nuevos ni migraciones.
    // Anulación: restringida a Administrador por verificación de rol en backend.

    /// <summary>
    /// Crea un ingreso asociado a su proveedor (RF-036, RF-037), registra
    /// cantidades y costos (RF-039) e incrementa el stock automáticamente (RF-038).
    /// Empleado, Operador y Administrador pueden registrar compras.
    /// </summary>
    [HttpPost]
    [RequirePermission("productos.consultar")]
    public async Task<ActionResult<IngresoMercaderiaDto>> CreateIngreso(IngresoMercaderiaCreateDto dto)
    {
        var validation = await _createValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var ingreso = await _ingresoService.CreateAsync(dto);
        return CreatedAtAction(nameof(GetIngreso), new { id = ingreso.Id }, ingreso);
    }

    /// <summary>
    /// Anula una compra (Etapa 5): conserva el registro completo, revierte
    /// las cantidades incorporadas al stock y hace que sus aplicaciones de
    /// pago dejen de computar en la cuenta corriente. No crea ni modifica
    /// movimientos de caja. Operación definitiva y atómica.
    /// Sólo Administrador: la anulación revierte stock y deuda, por lo que no
    /// comparte el permiso de alta (que sí tienen Empleado y Operador).
    /// </summary>
    [HttpPost("{id:int}/anular")]
    [Authorize]
    public async Task<ActionResult<IngresoMercaderiaDto>> AnularIngreso(
        int id, AnularIngresoDto dto)
    {
        if (!await AdministradorGuard.EsAdministradorAsync(_usuarioService, User))
            return Forbid();

        var validation = await _anularValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var ingreso = await _ingresoService.AnularAsync(id, dto.Motivo);
        return Ok(ingreso);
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
