using Kiosco.Application.DTOs;
using Kiosco.Application.Helpers;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class ProductoService : IProductoService
{
    private readonly IProductoRepository _productoRepository;
    private readonly IRubroRepository _rubroRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IProveedorRepository _proveedorRepository;

    public ProductoService(
        IProductoRepository productoRepository,
        IRubroRepository rubroRepository,
        IStockRepository stockRepository,
        IProveedorRepository proveedorRepository)
    {
        _productoRepository = productoRepository;
        _rubroRepository = rubroRepository;
        _stockRepository = stockRepository;
        _proveedorRepository = proveedorRepository;
    }

    /// <summary>
    /// Construye y valida las filas de unión producto ↔ proveedor con su
    /// precio de compra. Proveedor inexistente → 404; precio 0 o negativo →
    /// 400 (BusinessRuleException). Precio vacío (null) = permitido.
    /// </summary>
    private async Task<List<ProductoProveedor>> BuildProveedoresAsync(
        List<ProveedorPrecioDto> proveedorPrecios)
    {
        var filas = new List<ProductoProveedor>();
        foreach (var item in proveedorPrecios)
        {
            if (!await _proveedorRepository.ExistsAsync(item.ProveedorId))
                throw new EntityNotFoundException(nameof(Proveedor), item.ProveedorId);

            if (item.PrecioCompra.HasValue && item.PrecioCompra.Value <= 0)
                throw new BusinessRuleException(
                    "El precio de compra debe ser mayor a cero o quedar vacío.");

            filas.Add(new ProductoProveedor
            {
                ProveedoresId = item.ProveedorId,
                PrecioCompra = item.PrecioCompra
            });
        }
        return filas;
    }

    public async Task<IEnumerable<ProductoDto>> GetAllAsync()
    {
        var productos = await _productoRepository.GetAllAsync();
        return productos.Select(p => p.ToDto());
    }

    public async Task<ProductoDto?> GetByIdAsync(int id)
    {
        var producto = await _productoRepository.GetByIdAsync(id);
        return producto?.ToDto();
    }

    public async Task<IEnumerable<ProductoDto>> SearchAsync(
        string? nombre,
        string? codigo,
        int? rubroId,
        bool? activo,
        bool? conStock)
    {
        var productos = await _productoRepository.SearchAsync(nombre, codigo, rubroId, activo, conStock);
        return productos.Select(p => p.ToDto());
    }

    public async Task<ProductoDto> CreateAsync(ProductoCreateDto dto)
    {
        // Normalización de textos tipeados a mano (misma regla que en la FE):
        // recorte + espacios internos colapsados, antes de cualquier chequeo.
        var nombre = Texto.Normalizar(dto.Nombre);
        var codigo = Texto.NormalizarCodigo(dto.Codigo);
        var descripcion = string.IsNullOrWhiteSpace(dto.Descripcion)
            ? null
            : dto.Descripcion.Trim();

        // Defensa: si lo único que traía eran espacios, no se crea la fila.
        if (nombre.Length == 0)
            throw new BusinessRuleException("El nombre es requerido.");
        if (codigo.Length == 0)
            throw new BusinessRuleException("El código es requerido.");

        // RF-076/RF-077: unicidad de código (índice único en BD).
        var codigoExistente = await _productoRepository.GetByCodigoAsync(codigo);
        if (codigoExistente != null)
            throw new BusinessRuleException($"Ya existe un producto con el código '{codigo}'.");

        if (!await _rubroRepository.ExistsAsync(dto.RubroId))
            throw new EntityNotFoundException(nameof(Rubro), dto.RubroId);

        var producto = new Producto
        {
            Nombre = nombre,
            Descripcion = descripcion,
            Codigo = codigo,
            RubroId = dto.RubroId,
            PrecioVenta = dto.PrecioVenta,
            Costo = dto.Costo,
            StockMinimo = dto.StockMinimo,
            // Relación N:M: vacío = sin proveedores asignados todavía.
            ProductoProveedores = await BuildProveedoresAsync(dto.ProveedorPrecios)
        };

        // Producto + fila de stock en una sola operación atómica: si algo
        // falla no queda el producto sin su fila de stock.
        var stock = new Stock { Cantidad = 0 };
        var created = await _productoRepository.CreateConStockAsync(producto, stock);

        return created.ToDto();
    }

    public async Task UpdateAsync(int id, ProductoUpdateDto dto)
    {
        var producto = await _productoRepository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Producto), id);

        // Misma normalización que en el alta (FE y API directa quedan iguales).
        var nombre = Texto.Normalizar(dto.Nombre);
        var codigo = Texto.NormalizarCodigo(dto.Codigo);
        if (nombre.Length == 0)
            throw new BusinessRuleException("El nombre es requerido.");
        if (codigo.Length == 0)
            throw new BusinessRuleException("El código es requerido.");

        var codigoExistente = await _productoRepository.GetByCodigoAsync(codigo);
        if (codigoExistente != null && codigoExistente.Id != id)
            throw new BusinessRuleException($"Ya existe un producto con el código '{codigo}'.");

        if (!await _rubroRepository.ExistsAsync(dto.RubroId))
            throw new EntityNotFoundException(nameof(Rubro), dto.RubroId);

        producto.Nombre = nombre;
        producto.Descripcion = string.IsNullOrWhiteSpace(dto.Descripcion)
            ? null
            : dto.Descripcion.Trim();
        producto.Codigo = codigo;
        producto.RubroId = dto.RubroId;
        producto.PrecioVenta = dto.PrecioVenta;
        producto.Costo = dto.Costo;
        producto.StockMinimo = dto.StockMinimo;
        // Relación N:M: sólo se reemplaza si el cliente envió la colección.
        // null = no vino en la petición → se conservan las relaciones
        // existentes (evita perder vínculos con compras históricas).
        if (dto.ProveedorPrecios != null)
            producto.ProductoProveedores = await BuildProveedoresAsync(dto.ProveedorPrecios);

        await _productoRepository.UpdateAsync(producto);
    }

    public async Task DeleteAsync(int id)
    {
        if (!await _productoRepository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Producto), id);

        await _productoRepository.DeleteAsync(id);
    }

    public async Task<ProductoDto> ReactivarAsync(int id)
    {
        var producto = await _productoRepository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Producto), id);

        // El mismo registro: no se cambian datos, relaciones, stock ni historial.
        if (!producto.Activo)
        {
            producto.Activo = true;
            await _productoRepository.UpdateAsync(producto);
        }

        return producto.ToDto();
    }
}
