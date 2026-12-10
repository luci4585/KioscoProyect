using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Concurrency;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class VentaRepository : GenericRepository<Venta>, IVentaRepository
{
    public VentaRepository(KioscoDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Venta>> GetAllAsync()
    {
        return await _context.Ventas
            .Include(v => v.Usuario)
            .OrderByDescending(v => v.Fecha)
            .ToListAsync();
    }

    public async Task<IEnumerable<Venta>> GetByFechaAsync(DateTime fecha)
    {
        return await _context.Ventas
            .Include(v => v.Usuario)
            .Where(v => v.Fecha.Date == fecha.Date)
            .OrderByDescending(v => v.Fecha)
            .ToListAsync();
    }

    public async Task<IEnumerable<Venta>> GetByRangoFechasAsync(DateTime desde, DateTime hasta)
    {
        return await _context.Ventas
            .Include(v => v.Usuario)
            .Where(v => v.Fecha >= desde && v.Fecha <= hasta)
            .OrderByDescending(v => v.Fecha)
            .ToListAsync();
    }

    public async Task<IEnumerable<Venta>> GetByRangoFechasConDetallesAsync(DateTime desde, DateTime hasta)
    {
        return await _context.Ventas
            .Include(v => v.Usuario)
            .Include(v => v.DetallesVenta)
                .ThenInclude(dv => dv.Producto)
            .Where(v => v.Fecha >= desde && v.Fecha <= hasta)
            .OrderByDescending(v => v.Fecha)
            .ToListAsync();
    }

    public async Task<Venta?> GetWithDetailsAsync(int id)
    {
        return await _context.Ventas
            .Include(v => v.Usuario)
            .Include(v => v.DetallesVenta)
                .ThenInclude(dv => dv.Producto)
            .FirstOrDefaultAsync(v => v.Id == id);
    }

    // ── Escrituras atómicas ─────────────────────────────────────────────────

    public async Task<Venta> CrearConEfectosAsync(
        Venta venta,
        IReadOnlyDictionary<int, int> decrementos,
        MovimientoCaja? movimiento)
    {
        // Misma compuerta que apertura/cierre/pagos/anulaciones: sin ella el
        // movimiento podría insertarse después del SUM del cierre y quedar en
        // una caja ya cerrada. Sólo se toma cuando la venta genera movimiento.
        var protegeCaja = movimiento != null;
        if (protegeCaja)
            await CajaWriteGate.Gate.WaitAsync();
        try
        {
            // Re-chequeo bajo la compuerta (el cierre también la toma): si la
            // caja se cerró mientras se procesaba la venta, se descarta todo en
            // lugar de dejar una venta sin su movimiento de caja.
            if (movimiento != null &&
                !await _context.Cajas.AnyAsync(c => c.Id == movimiento.CajaId && c.Abierta))
                throw new BusinessRuleException(
                    "La caja se cerró mientras se procesaba la venta; la venta no se guardó. Intente nuevamente.");

            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Se ordenan los productos para tomar los bloqueos siempre en el mismo
            // orden y evitar interbloqueos con compras/anulaciones concurrentes.
            var productos = decrementos.Keys.OrderBy(x => x).ToArray();
            var stocks = await CargarStocksBloqueados(productos, relacional);
            var porProducto = stocks.ToDictionary(s => s.ProductoId);

            var faltantes = decrementos
                .Where(par => !porProducto.TryGetValue(par.Key, out var stock) || stock.Cantidad < par.Value)
                .ToList();
            if (faltantes.Count > 0)
                throw new BusinessRuleException(
                    "Stock insuficiente; la venta no se registró. " +
                    string.Join(", ", faltantes.Select(f => $"producto {f.Key}: disponible " +
                        $"{(porProducto.TryGetValue(f.Key, out var s) ? s.Cantidad : 0)}, solicitado {f.Value}")));

            foreach (var par in decrementos)
                porProducto[par.Key].Cantidad -= par.Value;

            venta.FechaCreacion = DateTime.UtcNow;
            await _context.Ventas.AddAsync(venta);
            await _context.SaveChangesAsync();

            // Historial de stock: una fila por producto (agrupado) vinculada
            // a la venta. Misma transacción que el decremento.
            foreach (var par in decrementos)
            {
                await _context.MovimientosStock.AddAsync(new MovimientoStock
                {
                    ProductoId = par.Key,
                    TipoMovimiento = "Egreso",
                    Cantidad = par.Value,
                    Fecha = venta.Fecha,
                    Origen = "Venta",
                    OrigenId = venta.Id,
                    UsuarioId = venta.UsuarioId
                });
            }

            if (movimiento != null)
            {
                movimiento.VentaId = venta.Id;
                movimiento.Descripcion = $"Venta #{venta.Id}";
                movimiento.FechaCreacion = DateTime.UtcNow;
                await _context.MovimientosCaja.AddAsync(movimiento);
            }

            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();

            return venta;
        }
        finally
        {
            if (protegeCaja)
                CajaWriteGate.Gate.Release();
        }
    }

    public async Task AnularConEfectosAsync(
        int ventaId,
        int usuarioId,
        IReadOnlyDictionary<int, int> incrementos,
        int? cajaId,
        decimal montoCompensatorio)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Desadjuntar: en una carrera el identity map podría devolver la
            // venta con Anulada=false aunque otra solicitud ya la anuló.
            foreach (var entry in _context.ChangeTracker.Entries<Venta>()
                         .Where(e => e.Entity.Id == ventaId).ToList())
                entry.State = EntityState.Detached;

            var venta = await CargarVentaBloqueada(ventaId, relacional)
                ?? throw new EntityNotFoundException(nameof(Venta), ventaId);
            if (venta.Anulada)
                throw new BusinessRuleException("La venta ya está anulada.");

            // El egreso compensador NO lleva VentaId (índice único), por eso se
            // verifica por descripción antes de crearlo: reintentos no duplican.
            if (cajaId.HasValue &&
                await _context.MovimientosCaja.AnyAsync(m =>
                    m.CajaId == cajaId.Value &&
                    m.Descripcion == $"Anulación venta #{ventaId}"))
                throw new BusinessRuleException("La anulación de esta venta ya fue registrada en caja.");

            var productos = incrementos.Keys.OrderBy(x => x).ToArray();
            var stocks = await CargarStocksBloqueados(productos, relacional);
            var porProducto = stocks.ToDictionary(s => s.ProductoId);
            foreach (var par in incrementos)
            {
                if (!porProducto.TryGetValue(par.Key, out var stock))
                {
                    // Sin fila de stock (producto sin alta en compras): se crea
                    // para que la reposición quede registrada en lugar de
                    // descartarse en silencio y dejar el stock por debajo.
                    await _context.Stocks.AddAsync(new Stock
                    {
                        ProductoId = par.Key,
                        Cantidad = par.Value,
                        FechaCreacion = DateTime.UtcNow
                    });
                    continue;
                }
                stock.Cantidad += par.Value;
                stock.FechaModificacion = DateTime.UtcNow;
            }

            // Historial: la reposición queda como fila propia vinculada a la
            // venta anulada (la fila original de la venta se conserva).
            foreach (var par in incrementos)
            {
                await _context.MovimientosStock.AddAsync(new MovimientoStock
                {
                    ProductoId = par.Key,
                    TipoMovimiento = "Ingreso",
                    Cantidad = par.Value,
                    Fecha = DateTime.UtcNow,
                    Origen = "AnulacionVenta",
                    OrigenId = ventaId,
                    UsuarioId = usuarioId
                });
            }

            venta.Anulada = true;
            venta.FechaModificacion = DateTime.UtcNow;
            _context.Ventas.Attach(venta);
            var entryVenta = _context.Entry(venta);
            entryVenta.Property(v => v.Anulada).IsModified = true;
            entryVenta.Property(v => v.FechaModificacion).IsModified = true;

            if (cajaId.HasValue && montoCompensatorio > 0)
            {
                await _context.MovimientosCaja.AddAsync(new MovimientoCaja
                {
                    CajaId = cajaId.Value,
                    Fecha = DateTime.UtcNow,
                    FechaCreacion = DateTime.UtcNow,
                    TipoMovimiento = "Egreso",
                    Monto = montoCompensatorio,
                    Descripcion = $"Anulación venta #{ventaId}",
                    UsuarioId = usuarioId
                });
            }

            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    private Task<List<Stock>> CargarStocksBloqueados(int[] productos, bool relacional) =>
        relacional
            ? _context.Stocks
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""Stocks""
WHERE ""ProductoId"" = ANY({productos})
ORDER BY ""ProductoId""
FOR UPDATE")
                .ToListAsync()
            : _context.Stocks.Where(s => productos.Contains(s.ProductoId)).ToListAsync();

    private Task<Venta?> CargarVentaBloqueada(int id, bool relacional) =>
        relacional
            ? _context.Ventas
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""Ventas""
WHERE ""Id"" = {id}
FOR UPDATE")
                .FirstOrDefaultAsync()
            : _context.Ventas.FirstOrDefaultAsync(v => v.Id == id);
}
