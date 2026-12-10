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
public class StockController : ControllerBase
{
    private readonly IStockService _stockService;
    private readonly IUsuarioService _usuarioService;
    private readonly IValidator<StockMovimientoDto> _movimientoValidator;

    public StockController(
        IStockService stockService,
        IUsuarioService usuarioService,
        IValidator<StockMovimientoDto> movimientoValidator)
    {
        _stockService = stockService;
        _usuarioService = usuarioService;
        _movimientoValidator = movimientoValidator;
    }

    // Consulta: accesible a cualquier usuario interno autenticado (RF-021, RF-026).

    /// <summary>Cantidad disponible de todos los productos (RF-021).</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<StockDto>>> GetStock()
    {
        return Ok(await _stockService.GetAllAsync());
    }

    /// <summary>Productos con cantidad igual o inferior al mínimo (RF-026 — alertas).</summary>
    [HttpGet("alertas")]
    public async Task<ActionResult<IEnumerable<StockDto>>> GetAlertas()
    {
        return Ok(await _stockService.GetAlertasAsync());
    }

    /// <summary>Stock de un producto específico (RF-021).</summary>
    [HttpGet("producto/{productoId:int}")]
    public async Task<ActionResult<StockDto>> GetStockByProducto(int productoId)
    {
        var stock = await _stockService.GetByProductoAsync(productoId);
        if (stock == null)
            return NotFound();

        return Ok(stock);
    }

    /// <summary>
    /// Historial de movimientos de stock de un producto (consulta): compras,
    /// ventas, anulaciones, ajustes y apertura, con su referencia de origen.
    /// </summary>
    [HttpGet("producto/{productoId:int}/movimientos")]
    public async Task<ActionResult<IEnumerable<MovimientoStockDto>>> GetMovimientos(int productoId)
    {
        return Ok(await _stockService.GetMovimientosAsync(productoId));
    }

    // Movimientos: requieren el permiso "stock.gestionar" (RF-007, RNF-034).
    // Solo lo poseen Administrador y Operador Administrativo (semillas de RolPermisoConfiguration).

    /// <summary>Registra un ingreso y actualiza la cantidad disponible (RF-022).</summary>
    [HttpPost("ingreso")]
    [RequirePermission("stock.gestionar")]
    public async Task<ActionResult<StockDto>> Ingresar(StockMovimientoDto dto)
    {
        var validation = await _movimientoValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        return Ok(await _stockService.IngresarAsync(dto.ProductoId, dto.Cantidad, usuario?.Id));
    }

    /// <summary>
    /// Registra un egreso y actualiza la cantidad disponible (RF-023).
    /// Si supera el stock disponible responde 400 (RF-077).
    /// </summary>
    [HttpPost("egreso")]
    [RequirePermission("stock.gestionar")]
    public async Task<ActionResult<StockDto>> Egresar(StockMovimientoDto dto)
    {
        var validation = await _movimientoValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var usuario = await ResolveUsuarioAsync();
        return Ok(await _stockService.EgresarAsync(dto.ProductoId, dto.Cantidad, usuario?.Id));
    }

    private async Task<UsuarioDto?> ResolveUsuarioAsync()
    {
        // Mismo patrón que ProductosController: sin HttpContext (pruebas de
        // controller) no hay claims y se devuelve null sin lanzar.
        var firebaseUid = ControllerContext?.HttpContext?.User?
            .FindFirst("firebase_uid")?.Value;
        return string.IsNullOrEmpty(firebaseUid)
            ? null
            : await _usuarioService.GetByFirebaseUidAsync(firebaseUid);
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
