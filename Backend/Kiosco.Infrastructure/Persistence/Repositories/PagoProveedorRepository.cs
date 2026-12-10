using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Concurrency;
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

    public async Task<PagoProveedor?> GetByClaveIdempotenciaAsync(string clave)
    {
        return await _context.PagoProveedores
            .AsNoTracking()
            .Include(p => p.Aplicaciones)
            .Include(p => p.Usuario)
            .Include(p => p.MovimientoCaja)
            .FirstOrDefaultAsync(p => p.IdempotenciaClave == clave);
    }

    public async Task<List<string>> GetClavesAplicacionesExistentesAsync(IReadOnlyCollection<string> claves)
    {
        if (claves.Count == 0)
            return new List<string>();

        return await _context.PagoProveedorAplicaciones
            .AsNoTracking()
            .Where(a => claves.Contains(a.IdempotenciaClave!))
            .Select(a => a.IdempotenciaClave!)
            .Distinct()
            .ToListAsync();
    }

    public async Task<PagoProveedor> CreatePagoConMovimientoAsync(MovimientoCaja movimiento, PagoProveedor pago)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Re-chequeo de idempotencia DENTRO de la compuerta: una carrera
            // entre dos envíos simultáneos queda serializada aquí (en BD
            // además lo garantiza el índice único de la clave).
            if (pago.IdempotenciaClave != null)
            {
                var yaRegistrado = await _context.PagoProveedores
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IdempotenciaClave == pago.IdempotenciaClave);
                if (yaRegistrado != null)
                    return yaRegistrado; // reintento: se devuelve el pago existente
            }

            // Re-chequeo bajo la compuerta: la caja pudo cerrarse entre la
            // validación del servicio y este insert.
            if (!await _context.Cajas.AnyAsync(c => c.Id == movimiento.CajaId && c.Abierta))
                throw new BusinessRuleException("La caja indicada no está abierta.");

            // Re-chequeo del duplicado por referencia DENTRO de la compuerta:
            // dos envíos simultáneos con la misma referencia no pueden insertar
            // dos pagos (la compuerta los serializa y el segundo lo detecta).
            if (pago.Referencia != null &&
                await ExistePagoConReferenciaAsync(pago.ProveedorId, pago.Monto, pago.Referencia))
                throw new BusinessRuleException(
                    $"Ya existe un pago con la referencia '{pago.Referencia}'.");

            // Atómico: ambos inserts en la misma transacción de EF. Si algo
            // falla, no queda el egreso sin el pago ni el pago sin el egreso.
            await _context.MovimientosCaja.AddAsync(movimiento);

            // La relación no tiene navegación inversa: hay que fijar la clave
            // foránea explícitamente (pago.MovimientoCaja = movimiento).
            pago.MovimientoCaja = movimiento;

            await _context.PagoProveedores.AddAsync(pago);
            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return pago;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    public async Task<PagoProveedor> CreatePagoHistoricoAsync(PagoProveedor pago)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Mismo re-chequeo de idempotencia bajo la compuerta.
            if (pago.IdempotenciaClave != null)
            {
                var yaRegistrado = await _context.PagoProveedores
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IdempotenciaClave == pago.IdempotenciaClave);
                if (yaRegistrado != null)
                    return yaRegistrado;
            }

            // Mismo criterio de duplicado que en el pago con caja.
            if (pago.Referencia != null &&
                await ExistePagoConReferenciaAsync(pago.ProveedorId, pago.Monto, pago.Referencia))
                throw new BusinessRuleException(
                    $"Ya existe un pago con la referencia '{pago.Referencia}'.");

            // Pago realizado antes de usar el sistema: no existe egreso de caja
            // que registrar (nunca se crea un MovimientoCaja ficticio). La
            // restricción CK_PagoProveedores_OrigenCaja de la BD lo garantiza
            // también a nivel de datos.
            pago.MovimientoCajaId = null;
            pago.MovimientoCaja = null;

            await _context.PagoProveedores.AddAsync(pago);
            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return pago;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    public async Task AddAplicacionesAsync(int pagoProveedorId, IEnumerable<PagoProveedorAplicacion> aplicaciones)
    {
        var nuevas = aplicaciones.ToList();
        if (nuevas.Count == 0)
            return;

        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Re-chequeo de idempotencia bajo la compuerta: si otra solicitud
            // con las mismas claves ya insertó, se descartan aquí (en BD el
            // índice único de la clave lo garantiza además).
            var clavesNuevas = nuevas
                .Where(a => a.IdempotenciaClave != null)
                .Select(a => a.IdempotenciaClave!)
                .Distinct()
                .ToList();
            if (clavesNuevas.Count > 0)
            {
                var existentes = await _context.PagoProveedorAplicaciones
                    .AsNoTracking()
                    .Where(a => clavesNuevas.Contains(a.IdempotenciaClave!))
                    .Select(a => a.IdempotenciaClave!)
                    .ToListAsync();
                if (existentes.Count > 0)
                    nuevas = nuevas
                        .Where(a => a.IdempotenciaClave == null ||
                                    !existentes.Contains(a.IdempotenciaClave))
                        .ToList();
                if (nuevas.Count == 0)
                    return; // reintento total: ya estaba aplicado
            }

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

            // Nota: NO se rechaza por repetir (pago, compra, monto): dos
            // aplicaciones parciales legítimas pueden tener el mismo importe.
            // Los reintentos se descartan por clave de idempotencia en el
            // servicio, y el índice único de la clave lo garantiza en BD.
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
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    /// <summary>
    /// Reversión controlada del pago (atómica): marca el pago como revertido
    /// SIN borrarlo ni borrar sus aplicaciones, y agrega el ingreso
    /// compensatorio en caja cuando el pago tuvo egreso. La compuerta y el
    /// FOR UPDATE serializan dos reversiones concurrentes: la segunda ve
    /// Revertida=true y se rechaza (nunca dos veces).
    /// </summary>
    public async Task<PagoProveedor> RevertirPagoAsync(
        int pagoId, string? motivo, MovimientoCaja? compensacion)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // El servicio ya leyó el pago para validar: desadjuntarlo obliga a
            // releer su estado efectivo bajo el bloqueo.
            foreach (var entry in _context.ChangeTracker.Entries<PagoProveedor>()
                         .Where(e => e.Entity.Id == pagoId).ToList())
                entry.State = EntityState.Detached;

            var pago = await CargarPagoBloqueado(pagoId, relacional)
                ?? throw new EntityNotFoundException(nameof(PagoProveedor), pagoId);

            if (pago.Revertida)
                throw new BusinessRuleException("El pago ya fue revertido.");

            if (compensacion != null)
            {
                // Re-chequeo bajo la compuerta: la caja pudo cerrarse entre la
                // validación del servicio y este insert.
                if (!await _context.Cajas.AnyAsync(c =>
                        c.Id == compensacion.CajaId && c.Abierta))
                    throw new BusinessRuleException("La caja indicada no está abierta.");

                // Antiduplicado del compensador (mismo criterio que la
                // anulación de ventas): la descripción identifica al pago.
                if (await _context.MovimientosCaja.AnyAsync(m =>
                        m.CajaId == compensacion.CajaId &&
                        m.Descripcion == $"Reversión pago #{pagoId}"))
                    throw new BusinessRuleException(
                        "La reversión de este pago ya fue registrada en caja.");

                await _context.MovimientosCaja.AddAsync(compensacion);
            }

            pago.Revertida = true;
            pago.FechaReversion = DateTime.UtcNow;
            pago.MotivoReversion = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();

            var entryPago = _context.Entry(pago);
            entryPago.Property(p => p.Revertida).IsModified = true;
            entryPago.Property(p => p.FechaReversion).IsModified = true;
            entryPago.Property(p => p.MotivoReversion).IsModified = true;

            // Pago (y compensación, si hay) en la misma transacción: o entra
            // todo o no entra nada.
            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return pago;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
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
