using Kiosco.Application.DTOs;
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
        // RF-076/RF-077: unicidad de código (índice único en BD).
        var codigoExistente = await _productoRepository.GetByCodigoAsync(dto.Codigo);
        if (codigoExistente != null)
            throw new BusinessRuleException($"Ya existe un producto con el código '{dto.Codigo}'.");

        if (!await _rubroRepository.ExistsAsync(dto.RubroId))
            throw new EntityNotFoundException(nameof(Rubro), dto.RubroId);

        var producto = new Producto
        {
            Nombre = dto.Nombre,
            Descripcion = dto.Descripcion,
            Codigo = dto.Codigo,
            RubroId = dto.RubroId,
            PrecioVenta = dto.PrecioVenta,
            Costo = dto.Costo,
            StockMinimo = dto.StockMinimo,
            // Relación N:M: vacío = sin proveedores asignados todavía.
            ProductoProveedores = await BuildProveedoresAsync(dto.ProveedorPrecios)
        };

        var created = await _productoRepository.CreateAsync(producto);

        var stock = new Stock
        {
            ProductoId = created.Id,
            Cantidad = 0
        };
        await _stockRepository.CreateAsync(stock);

        return created.ToDto();
    }

    public async Task UpdateAsync(int id, ProductoUpdateDto dto)
    {
        var producto = await _productoRepository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Producto), id);

        var codigoExistente = await _productoRepository.GetByCodigoAsync(dto.Codigo);
        if (codigoExistente != null && codigoExistente.Id != id)
            throw new BusinessRuleException($"Ya existe un producto con el código '{dto.Codigo}'.");

        if (!await _rubroRepository.ExistsAsync(dto.RubroId))
            throw new EntityNotFoundException(nameof(Rubro), dto.RubroId);

        producto.Nombre = dto.Nombre;
        producto.Descripcion = dto.Descripcion;
        producto.Codigo = dto.Codigo;
        producto.RubroId = dto.RubroId;
        producto.PrecioVenta = dto.PrecioVenta;
        producto.Costo = dto.Costo;
        producto.StockMinimo = dto.StockMinimo;
        // Relación N:M: se reemplaza la colección completa (asociaciones y
        // precios por proveedor; la navegación viene cargada desde
        // GetByIdAsync, así EF calcula el alta y la baja).
        producto.ProductoProveedores = await BuildProveedoresAsync(dto.ProveedorPrecios);

        await _productoRepository.UpdateAsync(producto);
    }

    public async Task DeleteAsync(int id)
    {
        if (!await _productoRepository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Producto), id);

        await _productoRepository.DeleteAsync(id);
    }
}
