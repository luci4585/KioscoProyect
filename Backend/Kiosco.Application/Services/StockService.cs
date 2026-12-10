using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class StockService : IStockService
{
    private readonly IStockRepository _repository;
    private readonly IProductoRepository _productoRepository;

    public StockService(IStockRepository repository, IProductoRepository productoRepository)
    {
        _repository = repository;
        _productoRepository = productoRepository;
    }

    public async Task<IEnumerable<StockDto>> GetAllAsync()
    {
        var stocks = await _repository.GetAllAsync();
        return stocks.Select(s => s.ToDto());
    }

    public async Task<StockDto?> GetByProductoAsync(int productoId)
    {
        var stock = await _repository.GetByProductoAsync(productoId);
        return stock?.ToDto();
    }

    public async Task<IEnumerable<StockDto>> GetAlertasAsync()
    {
        var stocks = await _repository.GetAlertasAsync();
        return stocks.Select(s => s.ToDto());
    }

    public async Task<StockDto> IngresarAsync(int productoId, int cantidad, int? usuarioId = null)
    {
        var producto = await _productoRepository.GetByIdAsync(productoId)
            ?? throw new EntityNotFoundException(nameof(Producto), productoId);
        if (!producto.Activo)
            throw new BusinessRuleException(
                $"El producto '{producto.Nombre}' está dado de baja y no admite movimientos de stock.");

        var movimiento = new MovimientoStock
        {
            ProductoId = productoId,
            TipoMovimiento = "Ingreso",
            Cantidad = cantidad,
            Fecha = DateTime.UtcNow,
            Origen = "Ajuste",
            OrigenId = null,
            UsuarioId = usuarioId
        };

        var stock = await _repository.GetByProductoAsync(productoId);
        if (stock == null)
        {
            // Defensa: el producto existe pero no tiene fila de stock (RF-021).
            stock = new Stock { ProductoId = productoId, Cantidad = cantidad };
            await _repository.CrearConMovimientoAsync(stock, movimiento);
        }
        else
        {
            stock.Cantidad += cantidad;
            await _repository.ActualizarConMovimientoAsync(stock, movimiento);
        }

        var updated = await _repository.GetByProductoAsync(productoId)
            ?? throw new EntityNotFoundException(nameof(Stock), productoId);
        return updated.ToDto();
    }

    public async Task<StockDto> EgresarAsync(int productoId, int cantidad, int? usuarioId = null)
    {
        var producto = await _productoRepository.GetByIdAsync(productoId)
            ?? throw new EntityNotFoundException(nameof(Producto), productoId);
        if (!producto.Activo)
            throw new BusinessRuleException(
                $"El producto '{producto.Nombre}' está dado de baja y no admite movimientos de stock.");

        var stock = await _repository.GetByProductoAsync(productoId);
        if (stock == null || stock.Cantidad < cantidad)
            throw new BusinessRuleException(
                $"Stock insuficiente para '{stock?.Producto?.Nombre ?? $"producto {productoId}"}'. " +
                $"Disponible: {stock?.Cantidad ?? 0}; solicitado: {cantidad}.");

        var movimiento = new MovimientoStock
        {
            ProductoId = productoId,
            TipoMovimiento = "Egreso",
            Cantidad = cantidad,
            Fecha = DateTime.UtcNow,
            Origen = "Ajuste",
            OrigenId = null,
            UsuarioId = usuarioId
        };

        stock.Cantidad -= cantidad;
        await _repository.ActualizarConMovimientoAsync(stock, movimiento);

        var updated = await _repository.GetByProductoAsync(productoId)
            ?? throw new EntityNotFoundException(nameof(Stock), productoId);
        return updated.ToDto();
    }

    public async Task<IEnumerable<MovimientoStockDto>> GetMovimientosAsync(int productoId)
    {
        if (!await _productoRepository.ExistsAsync(productoId))
            throw new EntityNotFoundException(nameof(Producto), productoId);

        var movimientos = await _repository.GetMovimientosByProductoAsync(productoId);
        return movimientos.Select(m => new MovimientoStockDto
        {
            Id = m.Id,
            ProductoId = m.ProductoId,
            ProductoNombre = m.Producto?.Nombre ?? string.Empty,
            TipoMovimiento = m.TipoMovimiento,
            Cantidad = m.Cantidad,
            Fecha = m.Fecha,
            Origen = m.Origen,
            OrigenId = m.OrigenId,
            UsuarioNombre = m.Usuario == null
                ? null
                : $"{m.Usuario.Nombre} {m.Usuario.Apellido}"
        });
    }
}
