using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class PagoProveedorRepository : GenericRepository<PagoProveedor>, IPagoProveedorRepository
{
    public PagoProveedorRepository(KioscoDbContext context) : base(context)
    {
    }

    public async Task<IEnumerable<PagoProveedor>> GetByProveedorAsync(int proveedorId)
    {
        return await _context.PagoProveedores
            .AsNoTracking()
            .Include(p => p.MovimientoCaja)
            .Include(p => p.Usuario)
            .Include(p => p.Aplicaciones)
            .Where(p => p.ProveedorId == proveedorId)
            .OrderByDescending(p => p.Fecha)
            .ToListAsync();
    }

    public async Task<IEnumerable<PagoProveedor>> GetAllWithAplicacionesAsync()
    {
        return await _context.PagoProveedores
            .AsNoTracking()
            .Include(p => p.Aplicaciones)
            .Include(p => p.Usuario)
            .OrderBy(p => p.ProveedorId)
            .ThenByDescending(p => p.Fecha)
            .ToListAsync();
    }

    public async Task<PagoProveedor?> GetWithAplicacionesAsync(int id)
    {
        return await _context.PagoProveedores
            .AsNoTracking()
            .Include(p => p.Aplicaciones)
            .Include(p => p.Usuario)
            .Include(p => p.MovimientoCaja)
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<bool> ExistePagoConReferenciaAsync(int proveedorId, decimal monto, string referencia)
    {
        return await _context.PagoProveedores
            .AnyAsync(p =>
                p.ProveedorId == proveedorId &&
                p.Monto == monto &&
                p.Referencia == referencia);
    }

    public async Task<PagoProveedor> CreatePagoConMovimientoAsync(MovimientoCaja movimiento, PagoProveedor pago)
    {
        // Atómico: ambos inserts en la misma transacción de EF. Si algo
        // falla, no queda el egreso sin el pago ni el pago sin el egreso.
        await _context.MovimientosCaja.AddAsync(movimiento);

        // La relación no tiene navegación inversa, así que hay que fijar la
        // clave foránea explícitamente: sin esto MovimientoCajaId quedaría en
        // 0 (los Includes con INNER JOIN dejarían de ver el pago y en
        // PostgreSQL sería una violación de FK).
        pago.MovimientoCaja = movimiento;

        await _context.PagoProveedores.AddAsync(pago);
        await _context.SaveChangesAsync();
        return pago;
    }

    public async Task<PagoProveedor> CreatePagoHistoricoAsync(PagoProveedor pago)
    {
        // Pago realizado antes de usar el sistema: no existe egreso de caja
        // que registrar (nunca se crea un MovimientoCaja ficticio). La
        // restricción CK_PagoProveedores_OrigenCaja de la BD lo garantiza
        // también a nivel de datos.
        pago.MovimientoCajaId = null;
        pago.MovimientoCaja = null;

        await _context.PagoProveedores.AddAsync(pago);
        await _context.SaveChangesAsync();
        return pago;
    }

    public async Task AddAplicacionesAsync(int pagoProveedorId, IEnumerable<PagoProveedorAplicacion> aplicaciones)
    {
        var nuevas = aplicaciones.ToList();
        if (nuevas.Count == 0)
            return;

        var relacional = _context.Database.IsRelational();
        await using var transaccion =
            relacional ? await _context.Database.BeginTransactionAsync() : null;

        // El servicio ya leyó pago y compras para validar/formar el reparto.
        // Desadjuntarlos aquí obliga a releer su estado efectivo bajo los
        // bloqueos, evitando aplicar sobre una compra anulada concurrentemente.
        var idsCompras = nuevas.Select(a => a.IngresoMercaderiaId).Distinct().OrderBy(id => id).ToArray();
        foreach (var entry in _context.ChangeTracker.Entries<IngresoMercaderia>()
                     .Where(e => idsCompras.Contains(e.Entity.Id)).ToList())
            entry.State = EntityState.Detached;
        foreach (var entry in _context.ChangeTracker.Entries<PagoProveedor>()
                     .Where(e => e.Entity.Id == pagoProveedorId).ToList())
            entry.State = EntityState.Detached;

        var pago = await CargarPagoBloqueado(pagoProveedorId, relacional)
            ?? throw new EntityNotFoundException(nameof(PagoProveedor), pagoProveedorId);
        var compras = await CargarComprasBloqueadas(idsCompras, relacional);
        var comprasPorId = compras.ToDictionary(c => c.Id);

        foreach (var id in idsCompras)
        {
            if (!comprasPorId.ContainsKey(id))
                throw new EntityNotFoundException(nameof(IngresoMercaderia), id);
        }

        var acumuladoPorCompra = new Dictionary<int, decimal>();
        foreach (var aplicacion in nuevas)
        {
            var compra = comprasPorId[aplicacion.IngresoMercaderiaId];
            if (compra.Anulada)
                throw new BusinessRuleException(
                    $"La compra #{compra.Id} está anulada y no puede recibir aplicaciones de pago.");

            if (compra.ProveedorId != pago.ProveedorId)
                throw new BusinessRuleException(
                    $"La compra #{compra.Id} no pertenece al proveedor del pago.");

            if (aplicacion.Monto <= 0)
                throw new BusinessRuleException("El monto aplicado debe ser mayor a cero.");

            var yaAplicadoCompra = await _context.PagoProveedorAplicaciones
                .Where(a => a.IngresoMercaderiaId == compra.Id)
                .SumAsync(a => (decimal?)a.Monto) ?? 0m;
            var aplicadoEnEsteReparto = acumuladoPorCompra.GetValueOrDefault(compra.Id);
            var totalCompra = compra.Detalles.Sum(d => d.Cantidad * d.CostoUnitario);
            if (yaAplicadoCompra + aplicadoEnEsteReparto + aplicacion.Monto > totalCompra)
                throw new BusinessRuleException(
                    $"La aplicación excede el total de la compra #{compra.Id}: total {totalCompra:0.##}, " +
                    $"ya aplicado {yaAplicadoCompra + aplicadoEnEsteReparto:0.##}.");

            acumuladoPorCompra[compra.Id] = aplicadoEnEsteReparto + aplicacion.Monto;
        }

        // Revalidar bajo el bloqueo del pago. Aplicaciones a compras anuladas
        // ya fueron liberadas y no cuentan para el monto disponible.
        var yaAplicadoVigente = await _context.PagoProveedorAplicaciones
            .Join(_context.IngresosMercaderia,
                a => a.IngresoMercaderiaId,
                i => i.Id,
                (a, i) => new { a, i })
            .Where(x => x.a.PagoProveedorId == pagoProveedorId && !x.i.Anulada)
            .SumAsync(x => (decimal?)x.a.Monto) ?? 0m;
        var montoNuevo = nuevas.Sum(a => a.Monto);
        if (montoNuevo > pago.Monto - yaAplicadoVigente)
            throw new BusinessRuleException(
                $"El pago tiene {pago.Monto - yaAplicadoVigente:0.##} sin aplicar; " +
                $"no puede aplicar {montoNuevo:0.##}.");

        foreach (var aplicacion in nuevas)
        {
            aplicacion.PagoProveedorId = pagoProveedorId;
            await _context.PagoProveedorAplicaciones.AddAsync(aplicacion);
        }
        // Una transacción: toda la distribución entra completa o no entra.
        await _context.SaveChangesAsync();

        if (transaccion != null)
            await transaccion.CommitAsync();
    }

    private Task<PagoProveedor?> CargarPagoBloqueado(int id, bool relacional) =>
        relacional
            ? _context.PagoProveedores
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""PagoProveedores""
WHERE ""Id"" = {id}
FOR UPDATE")
                .FirstOrDefaultAsync()
            : _context.PagoProveedores.FirstOrDefaultAsync(p => p.Id == id);

    private Task<List<IngresoMercaderia>> CargarComprasBloqueadas(int[] ids, bool relacional) =>
        relacional
            ? _context.IngresosMercaderia
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""IngresosMercaderia""
WHERE ""Id"" = ANY({ids})
ORDER BY ""Id""
FOR UPDATE")
                .Include(i => i.Detalles)
                .ToListAsync()
            : _context.IngresosMercaderia
                .Where(i => ids.Contains(i.Id))
                .Include(i => i.Detalles)
                .OrderBy(i => i.Id)
                .ToListAsync();
}
