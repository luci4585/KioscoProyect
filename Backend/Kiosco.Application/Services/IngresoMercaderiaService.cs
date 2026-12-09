using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class IngresoMercaderiaService : IIngresoMercaderiaService
{
    private readonly IIngresoMercaderiaRepository _repository;
    private readonly IProveedorRepository _proveedorRepository;
    private readonly IProductoRepository _productoRepository;
    private readonly IStockRepository _stockRepository;

    public IngresoMercaderiaService(
        IIngresoMercaderiaRepository repository,
        IProveedorRepository proveedorRepository,
        IProductoRepository productoRepository,
        IStockRepository stockRepository)
    {
        _repository = repository;
        _proveedorRepository = proveedorRepository;
        _productoRepository = productoRepository;
        _stockRepository = stockRepository;
    }

    public async Task<IEnumerable<IngresoMercaderiaDto>> GetAllAsync()
    {
        var ingresos = await _repository.GetAllAsync();
        return ingresos.Select(i => i.ToDto());
    }

    public async Task<IngresoMercaderiaDto?> GetByIdAsync(int id)
    {
        var ingreso = await _repository.GetWithDetailsAsync(id);
        return ingreso?.ToDto();
    }

    public async Task<IngresoMercaderiaDto> CreateAsync(IngresoMercaderiaCreateDto dto)
    {
        if (!await _proveedorRepository.ExistsAsync(dto.ProveedorId))
            throw new EntityNotFoundException(nameof(Proveedor), dto.ProveedorId);

        var detalles = new List<DetalleIngresoMercaderia>();
        foreach (var detalleDto in dto.Detalles)
        {
            var producto = await _productoRepository.GetByIdAsync(detalleDto.ProductoId)
                ?? throw new EntityNotFoundException(nameof(Producto), detalleDto.ProductoId);

            // Relación N:M producto ↔ proveedor: el producto debe corresponder
            // al proveedor de la compra (decisión del responsable). Regla
            // estricta: un producto SIN proveedores asignados también se
            // rechaza, hasta que se carguen los datos reales de asociación.
            if (producto.ProductoProveedores == null || producto.ProductoProveedores.Count == 0)
                throw new BusinessRuleException(
                    $"El producto '{producto.Nombre}' no tiene proveedores asignados.");

            if (!producto.ProductoProveedores.Any(x => x.ProveedoresId == dto.ProveedorId))
                throw new BusinessRuleException(
                    $"El producto '{producto.Nombre}' no corresponde al proveedor de la compra.");

            detalles.Add(new DetalleIngresoMercaderia
            {
                ProductoId = detalleDto.ProductoId,
                Cantidad = detalleDto.Cantidad,
                CostoUnitario = detalleDto.CostoUnitario
            });
        }

        var ingreso = new IngresoMercaderia
        {
            Fecha = DateTime.UtcNow,
            ProveedorId = dto.ProveedorId,
            Observaciones = dto.Observaciones,
            Detalles = detalles
        };

        var created = await _repository.CreateAsync(ingreso);

        foreach (var detalle in detalles)
        {
            var stock = await _stockRepository.GetByProductoAsync(detalle.ProductoId);
            if (stock != null)
            {
                stock.Cantidad += detalle.Cantidad;
                await _stockRepository.UpdateAsync(stock);
            }
            else
            {
                await _stockRepository.CreateAsync(new Stock
                {
                    ProductoId = detalle.ProductoId,
                    Cantidad = detalle.Cantidad
                });
            }
        }

        // Devuelve el ingreso con proveedor y productos resueltos: la respuesta
        // del alta debe tener las mismas descripciones que la consulta por id.
        var completo = await _repository.GetWithDetailsAsync(created.Id) ?? created;
        return completo.ToDto();
    }

    public async Task<IngresoMercaderiaDto> AnularAsync(int id, string? motivo)
    {
        var ingreso = await _repository.GetWithDetailsAsync(id)
            ?? throw new EntityNotFoundException(nameof(IngresoMercaderia), id);

        if (ingreso.Anulada)
            throw new BusinessRuleException("La compra ya está anulada.");

        if (ingreso.Detalles == null || ingreso.Detalles.Count == 0)
            throw new BusinessRuleException("La compra no tiene detalles para revertir.");

        // Una compra puede repetir el mismo producto en varias líneas: se
        // revierte el total por producto (la misma regla con la que se
        // incorporó al stock en CreateAsync).
        var cantidades = ingreso.Detalles
            .GroupBy(d => d.ProductoId)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));

        // Transacción + bloqueo + chequeo de stock: todo o nada.
        await _repository.AnularConReversionAsync(id, motivo, cantidades);

        var completo = await _repository.GetWithDetailsAsync(id) ?? ingreso;
        return completo.ToDto();
    }
}
