using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Fechas;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Concurrency;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class CajaRepository : GenericRepository<Caja>, ICajaRepository
{
    public CajaRepository(KioscoDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Caja>> GetAllAsync()
    {
        // Historial de cajas (RF-058): aperturas y cierres con sus usuarios.
        return await _context.Cajas
            .Include(c => c.UsuarioApertura)
            .Include(c => c.UsuarioCierre)
            .OrderByDescending(c => c.FechaApertura)
            .ToListAsync();
    }

    public async Task<Caja?> GetCajaAbiertaAsync()
    {
        return await _context.Cajas
            .Include(c => c.UsuarioApertura)
            .FirstOrDefaultAsync(c => c.Abierta);
    }

    public async Task<Caja?> GetWithMovimientosAsync(int id)
    {
        return await _context.Cajas
            .Include(c => c.UsuarioApertura)
            .Include(c => c.UsuarioCierre)
            .Include(c => c.Movimientos)
                .ThenInclude(m => m.Usuario)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<IEnumerable<Caja>> GetByFechaAsync(DateTime fecha)
    {
        // Día de negocio en hora argentina: [00:00 local, 00:00 local del
        // día siguiente) convertido a UTC (FechaNegocio).
        var desde = FechaNegocio.InicioDiaUtc(fecha);
        var hasta = FechaNegocio.FinDiaUtcExclusivo(fecha);
        return await _context.Cajas
            .Include(c => c.UsuarioApertura)
            .Include(c => c.UsuarioCierre)
            .Where(c => c.FechaApertura >= desde && c.FechaApertura < hasta)
            .OrderByDescending(c => c.FechaApertura)
            .ToListAsync();
    }

    public async Task<IEnumerable<Caja>> GetByRangoFechasAsync(DateTime desde, DateTime hasta)
    {
        // 'desde' y 'hasta' son inicios de día de negocio (Kind=Utc); se
        // incluyen completos ambos extremos (hasta en exclusivo al día siguiente).
        var inicio = FechaNegocio.InicioDiaUtc(desde);
        var fin = FechaNegocio.FinDiaUtcExclusivo(hasta);
        return await _context.Cajas
            .Include(c => c.UsuarioApertura)
            .Include(c => c.UsuarioCierre)
            .Include(c => c.Movimientos)
                .ThenInclude(m => m.Usuario)
            .Where(c => c.FechaApertura >= inicio && c.FechaApertura < fin)
            .OrderByDescending(c => c.FechaApertura)
            .ToListAsync();
    }

    // ── Escrituras atómicas (RF-054 / RF-056) ───────────────────────────────

    public async Task<Caja> AbrirConBloqueoAsync(Caja caja)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            // Re-chequeo dentro de la compuerta: dos POST simultáneos no pueden
            // crear dos cajas abiertas aunque ambos hayan leído "ninguna".
            if (await _context.Cajas.AnyAsync(c => c.Abierta))
                throw new BusinessRuleException(
                    "Ya existe una caja abierta. Debe cerrarla antes de abrir una nueva.");

            caja.FechaCreacion = DateTime.UtcNow;
            await _context.Cajas.AddAsync(caja);
            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return caja;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    public async Task<Caja> CerrarConBloqueoAsync(
        int cajaId, DateTime fechaCierre, decimal montoFinalInformado, int usuarioId)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            foreach (var entry in _context.ChangeTracker.Entries<Caja>()
                         .Where(e => e.Entity.Id == cajaId).ToList())
                entry.State = EntityState.Detached;

            var caja = await CargarCajaBloqueada(cajaId, relacional)
                ?? throw new EntityNotFoundException(nameof(Caja), cajaId);
            if (!caja.Abierta)
                throw new BusinessRuleException("La caja ya está cerrada.");

            // SUM en BD dentro de la transacción: incluye movimientos recién
            // insertados por ventas/pagos y evita calcular con una copia vieja.
            // Mismo criterio que el informe diario: sólo movimientos activos.
            var ingresos = await _context.MovimientosCaja
                .Where(m => m.CajaId == cajaId && m.Activo && m.TipoMovimiento == "Ingreso")
                .SumAsync(m => (decimal?)m.Monto) ?? 0m;
            var egresos = await _context.MovimientosCaja
                .Where(m => m.CajaId == cajaId && m.Activo && m.TipoMovimiento == "Egreso")
                .SumAsync(m => (decimal?)m.Monto) ?? 0m;
            var saldoCalculado = caja.MontoInicial + ingresos - egresos;

            caja.FechaCierre = fechaCierre;
            caja.MontoFinal = montoFinalInformado;
            caja.UsuarioCierreId = usuarioId;
            caja.Abierta = false;
            caja.Diferencia = montoFinalInformado - saldoCalculado;
            caja.FechaModificacion = DateTime.UtcNow;

            _context.Cajas.Attach(caja);
            var entradaCaja = _context.Entry(caja);
            entradaCaja.Property(c => c.FechaCierre).IsModified = true;
            entradaCaja.Property(c => c.MontoFinal).IsModified = true;
            entradaCaja.Property(c => c.UsuarioCierreId).IsModified = true;
            entradaCaja.Property(c => c.Abierta).IsModified = true;
            entradaCaja.Property(c => c.Diferencia).IsModified = true;
            entradaCaja.Property(c => c.FechaModificacion).IsModified = true;

            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return caja;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }

    private Task<Caja?> CargarCajaBloqueada(int id, bool relacional) =>
        relacional
            ? _context.Cajas
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""Cajas""
WHERE ""Id"" = {id}
FOR UPDATE")
                .Include(c => c.Movimientos)
                .FirstOrDefaultAsync()
            : _context.Cajas
                .Include(c => c.Movimientos)
                .FirstOrDefaultAsync(c => c.Id == id);

    /// <summary>
    /// Movimiento de caja con la misma compuerta que apertura/cierre: evita
    /// que un movimiento se inserte mientras otra solicitud cierra la caja.
    /// </summary>
    public async Task<MovimientoCaja> CrearMovimientoConBloqueoAsync(MovimientoCaja movimiento)
    {
        await CajaWriteGate.Gate.WaitAsync();
        try
        {
            var relacional = _context.Database.IsRelational();
            await using var transaccion =
                relacional ? await _context.Database.BeginTransactionAsync() : null;

            var caja = await _context.Cajas
                .FirstOrDefaultAsync(c => c.Id == movimiento.CajaId && c.Abierta)
                ?? throw new BusinessRuleException("La caja indicada no está abierta.");

            movimiento.FechaCreacion = DateTime.UtcNow;
            await _context.MovimientosCaja.AddAsync(movimiento);
            await _context.SaveChangesAsync();
            if (transaccion != null)
                await transaccion.CommitAsync();
            return movimiento;
        }
        finally
        {
            CajaWriteGate.Gate.Release();
        }
    }
}
