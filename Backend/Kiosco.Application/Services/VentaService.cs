using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class VentaService : IVentaService
{
    private readonly IVentaRepository _ventaRepository;
    private readonly IProductoRepository _productoRepository;
    private readonly IStockRepository _stockRepository;
    private readonly ICajaRepository _cajaRepository;
    private readonly IMovimientoCajaRepository _movimientoCajaRepository;

    public VentaService(
        IVentaRepository ventaRepository,
        IProductoRepository productoRepository,
        IStockRepository stockRepository,
        ICajaRepository cajaRepository,
        IMovimientoCajaRepository movimientoCajaRepository)
    {
        _ventaRepository = ventaRepository;
        _productoRepository = productoRepository;
        _stockRepository = stockRepository;
        _cajaRepository = cajaRepository;
        _movimientoCajaRepository = movimientoCajaRepository;
    }

    public async Task<IEnumerable<VentaDto>> GetAllAsync()
    {
        var ventas = await _ventaRepository.GetAllAsync();
        return ventas.Select(v => v.ToDto());
    }

    public async Task<VentaDto?> GetByIdAsync(int id)
    {
        var venta = await _ventaRepository.GetWithDetailsAsync(id);
        return venta?.ToDto();
    }

    public async Task<VentaDto> CreateAsync(VentaCreateDto dto, int usuarioId)
    {
        decimal total = 0;
        var detalles = new List<DetalleVenta>();

        // RF-047 / RF-025: la cantidad vendida no puede superar el stock
        // disponible. Se valida AGRUPANDO por producto, porque el mismo
        // producto puede repetirse en varias líneas de la venta: chequear
        // línea por línea permitiría superar el stock (5 + 5 con stock 8).
        // Esta es la validación definitiva del negocio.
        var requeridoPorProducto = dto.Detalles
            .GroupBy(d => d.ProductoId)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));

        var productos = new Dictionary<int, Producto>();
        foreach (var par in requeridoPorProducto)
        {
            var producto = await _productoRepository.GetByIdAsync(par.Key)
                ?? throw new EntityNotFoundException(nameof(Producto), par.Key);
            if (!producto.Activo)
                throw new BusinessRuleException(
                    $"El producto '{producto.Nombre}' está dado de baja y no puede venderse.");
            productos[par.Key] = producto;

            if (!await _stockRepository.HayStockSuficienteAsync(par.Key, par.Value))
                throw new BusinessRuleException(
                    $"Stock insuficiente para '{producto.Nombre}'. " +
                    $"Stock actual: {producto.Stock?.Cantidad ?? 0}. " +
                    $"Cantidad solicitada: {par.Value}.");
        }

        foreach (var detalleDto in dto.Detalles)
        {
            var producto = productos[detalleDto.ProductoId];

            var subtotal = producto.PrecioVenta * detalleDto.Cantidad;
            total += subtotal;

            detalles.Add(new DetalleVenta
            {
                ProductoId = detalleDto.ProductoId,
                Cantidad = detalleDto.Cantidad,
                PrecioUnitario = producto.PrecioVenta,
                Subtotal = subtotal
            });
        }

        var venta = new Venta
        {
            Fecha = DateTime.UtcNow,
            UsuarioId = usuarioId,
            Total = total,
            MetodoPago = dto.MetodoPago,
            Anulada = false,
            DetallesVenta = detalles
        };

        // RF-053: movimiento de caja sólo si hay una caja abierta. El repositorio
        // persiste venta + detalles + descuento de stock + movimiento en UNA
        // transacción: si falla cualquier paso, no queda venta huérfana.
        var cajaAbierta = await _cajaRepository.GetCajaAbiertaAsync();
        MovimientoCaja? movimiento = null;
        if (cajaAbierta != null)
        {
            movimiento = new MovimientoCaja
            {
                CajaId = cajaAbierta.Id,
                Fecha = DateTime.UtcNow,
                TipoMovimiento = "Ingreso",
                Monto = total,
                Descripcion = "Venta", // se completa con el id asignado en el repositorio
                UsuarioId = usuarioId
            };
        }

        var created = await _ventaRepository.CrearConEfectosAsync(
            venta,
            requeridoPorProducto,
            movimiento);

        // Respuesta con usuario y productos resueltos.
        var completo = await _ventaRepository.GetWithDetailsAsync(created.Id) ?? created;
        return completo.ToDto();
    }

    public async Task AnularAsync(int id, int usuarioId)
    {
        var venta = await _ventaRepository.GetWithDetailsAsync(id)
            ?? throw new EntityNotFoundException(nameof(Venta), id);

        if (venta.Anulada)
            throw new BusinessRuleException("La venta ya está anulada.");

        // RF-050/RF-053 + decisión M10: el egreso compensador se registra en
        // la caja donde entró la venta SI sigue abierta; si esa caja ya se
        // cerró, en la caja actualmente abierta (nunca se reabre ni se
        // modifica un cierre histórico). Sin caja abierta no se anula nada.
        int? cajaCompensacion = null;
        decimal montoCompensatorio = 0;
        var movimiento = await _movimientoCajaRepository.GetByVentaIdAsync(id);
        if (movimiento != null)
        {
            var caja = await _cajaRepository.GetByIdAsync(movimiento.CajaId);
            if (caja is { Abierta: true })
            {
                cajaCompensacion = movimiento.CajaId;
                montoCompensatorio = movimiento.Monto;
            }
            else
            {
                var abierta = await _cajaRepository.GetCajaAbiertaAsync()
                    ?? throw new BusinessRuleException(
                        "No hay una caja abierta para registrar el egreso compensador " +
                        $"de la anulación de la venta #{id}. Abra una caja e intente " +
                        "nuevamente: no se modificó nada.");
                cajaCompensacion = abierta.Id;
                montoCompensatorio = movimiento.Monto;
            }
        }

        var incrementos = venta.DetallesVenta
            .GroupBy(d => d.ProductoId)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));

        // Una sola operación: marca, stock y egreso compensador juntos, con
        // bloqueo de la venta para que dos solicitudes no dupliquen efectos.
        await _ventaRepository.AnularConEfectosAsync(
            id, usuarioId, incrementos, cajaCompensacion, montoCompensatorio);
    }

    public async Task ReactivarAsync(int id)
    {
        var venta = await _ventaRepository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Venta), id);

        if (!venta.Anulada)
            throw new BusinessRuleException("La venta ya está activa.");

        // Reactivación mínima: sólo se vuelve a poner la venta en vigencia.
        // NO se toca stock, caja, importes ni detalles — la anulación ya
        // había revertido sus efectos y reactivar no debe duplicarlos.
        venta.Anulada = false;
        await _ventaRepository.UpdateAsync(venta);
    }
}
