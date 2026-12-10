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
public class ProductosController : ControllerBase
{
    private readonly IProductoService _productoService;
    private readonly IValidator<ProductoCreateDto> _createValidator;
    private readonly IValidator<ProductoUpdateDto> _updateValidator;
    private readonly IUsuarioService _usuarioService;

    public ProductosController(
        IProductoService productoService,
        IValidator<ProductoCreateDto> createValidator,
        IValidator<ProductoUpdateDto> updateValidator,
        IUsuarioService usuarioService)
    {
        _productoService = productoService;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _usuarioService = usuarioService;
    }

    // El Empleado no debe recibir el estado activo/inactivo del producto; el
    // resto de los roles conserva la respuesta completa.
    private async Task<IEnumerable<ProductoDto>> OcultarEstadoSiEmpleadoAsync(
        IEnumerable<ProductoDto> productos)
    {
        var uid = ControllerContext?.HttpContext?.User?.FindFirst("firebase_uid")?.Value;
        if (string.IsNullOrEmpty(uid)) return productos;

        // El Select del servicio es diferido: materializar antes de mutar para
        // que la respuesta sea la misma colección modificada.
        var lista = productos.ToList();
        var usuario = await _usuarioService.GetByFirebaseUidAsync(uid);
        if (usuario?.RolNombre == "Empleado")
            foreach (var producto in lista) producto.Activo = null;

        return lista;
    }

    // ── Consulta (RF-015, RF-016) ───────────────────────────────────────────

    [HttpGet]
    [RequirePermission("productos.consultar")]
    public async Task<ActionResult<IEnumerable<ProductoDto>>> GetProductos()
    {
        return Ok(await OcultarEstadoSiEmpleadoAsync(await _productoService.GetAllAsync()));
    }

    /// <summary>
    /// Búsqueda con filtros (RF-016): nombre, código, rubro, estado y
    /// disponibilidad de stock. Parámetros opcionales; sin filtros = todos.
    /// </summary>
    /// <remarks>
    /// Sin filtro de estado y siendo Administrador devuelve activos Y bajas
    /// (el listado del módulo Productos debe mostrar ambos; la columna
    /// Estado los distingue). Los filtros explícitos (true/false) y el
    /// resto de los roles conservan el comportamiento anterior.
    /// </remarks>
    [HttpGet("buscar")]
    [RequirePermission("productos.consultar")]
    public async Task<ActionResult<IEnumerable<ProductoDto>>> Search(
        [FromQuery] string? nombre,
        [FromQuery] string? codigo,
        [FromQuery] int? rubroId,
        [FromQuery] bool? activo,
        [FromQuery] bool? conStock)
    {
        IEnumerable<ProductoDto> productos;

        if (activo == null && await EsAdministradorAsync())
        {
            var activos = await _productoService.SearchAsync(
                nombre, codigo, rubroId, activo: true, conStock);
            var inactivos = await _productoService.SearchAsync(
                nombre, codigo, rubroId, activo: false, conStock);
            productos = activos.Concat(inactivos);
        }
        else
        {
            productos = await _productoService.SearchAsync(
                nombre, codigo, rubroId, activo, conStock);
        }

        return Ok(await OcultarEstadoSiEmpleadoAsync(productos));
    }

    /// <summary>
    /// Administrador activo, con el mismo criterio que
    /// <see cref="AdministradorGuard"/>. Sin claims (consultas sin sesión en
    /// pruebas) → false: la respuesta queda exactamente como antes.
    /// </summary>
    private async Task<bool> EsAdministradorAsync()
    {
        var principal = ControllerContext?.HttpContext?.User;
        return principal != null &&
            await AdministradorGuard.EsAdministradorAsync(_usuarioService, principal);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("productos.consultar")]
    public async Task<ActionResult<ProductoDto>> GetProducto(int id)
    {
        var producto = await _productoService.GetByIdAsync(id);
        if (producto == null)
            return NotFound();

        return Ok((await OcultarEstadoSiEmpleadoAsync(new[] { producto })).First());
    }

    // ── Escritura (RF-013, RF-017, RF-018, RF-019) ─────────────────────────

    [HttpPost]
    [RequirePermission("productos.crear")]
    public async Task<ActionResult<ProductoDto>> CreateProducto(ProductoCreateDto dto)
    {
        var validation = await _createValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var producto = await _productoService.CreateAsync(dto);
        return CreatedAtAction(nameof(GetProducto), new { id = producto.Id }, producto);
    }

    [HttpPut("{id:int}")]
    [RequirePermission("productos.editar")]
    public async Task<IActionResult> UpdateProducto(int id, ProductoUpdateDto dto)
    {
        var validation = await _updateValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        await _productoService.UpdateAsync(id, dto);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("productos.eliminar")]
    public async Task<IActionResult> DeleteProducto(int id)
    {
        await _productoService.DeleteAsync(id);
        return NoContent();
    }

    /// <summary>
    /// Reactiva un producto dado de baja conservando el mismo registro
    /// (id, código, relaciones, stock e historial). Sólo Administrador.
    /// </summary>
    [HttpPut("{id:int}/reactivar")]
    [Authorize]
    public async Task<ActionResult<ProductoDto>> ReactivarProducto(int id)
    {
        if (!await AdministradorGuard.EsAdministradorAsync(_usuarioService, User))
            return Forbid();

        return Ok(await _productoService.ReactivarAsync(id));
    }

    // ── Utilidades ──────────────────────────────────────────────────────────

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.Results.ValidationResult validation)
    {
        return validation.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).ToArray());
    }
}
