using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class StockRepository : GenericRepository<Stock>, IStockRepository
{
    public StockRepository(KioscoDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Stock>> GetAllAsync()
    {
        return await _context.Stocks
            .Include(s => s.Producto)
            .Where(s => s.Activo)
            .ToListAsync();
    }

    public async Task<Stock?> GetByProductoAsync(int productoId)
    {
        return await _context.Stocks
            .Include(s => s.Producto)
            .FirstOrDefaultAsync(s => s.ProductoId == productoId);
    }

    public async Task<bool> HayStockSuficienteAsync(int productoId, int cantidad)
    {
        var stock = await _context.Stocks
            .FirstOrDefaultAsync(s => s.ProductoId == productoId);

        return stock != null && stock.Cantidad >= cantidad;
    }

    /// <summary>
    /// Persiste el delta entre la cantidad actual de la entidad y su valor
    /// original como una actualización relativa en la base de datos. Esto
    /// evita perder incrementos/decrementos concurrentes mientras una
    /// anulación de compra mantiene un bloqueo FOR UPDATE sobre el stock.
    ///
    /// Si el delta es negativo, la condición Cantidad >= -delta protege el
    /// invariante de que el stock nunca quede negativo, incluso cuando otra
    /// operación lo haya cambiado después de la lectura del servicio.
    /// Las pruebas unitarias con EF InMemory usan el comportamiento genérico.
    /// </summary>
    public override async Task UpdateAsync(Stock entity)
    {
        var entry = _context.Entry(entity);

        // Los servicios existentes cargan el stock mediante GetByProductoAsync
        // antes de modificarlo. Para una entidad detached, preservar el
        // comportamiento genérico preexistente.
        if (entry.State == EntityState.Detached || !_context.Database.IsRelational())
        {
            await base.UpdateAsync(entity);
            return;
        }

        var cantidadOriginal = entry.Property(s => s.Cantidad).OriginalValue;
        var delta = entity.Cantidad - cantidadOriginal;
        var productoId = entity.ProductoId;
        var fechaModificacion = DateTime.UtcNow;

        var query = _context.Stocks.Where(s => s.ProductoId == productoId);
        if (delta < 0)
            query = query.Where(s => s.Cantidad >= -delta);

        var actualizadas = await query.ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.Cantidad, s => s.Cantidad + delta)
            .SetProperty(s => s.FechaModificacion, (DateTime?)fechaModificacion));

        // EF ExecuteUpdate no sincroniza el ChangeTracker; quitar la entidad
        // evita que un SaveChanges posterior escriba una cantidad obsoleta.
        entry.State = EntityState.Detached;

        if (actualizadas == 0)
        {
            var existe = await _context.Stocks.AnyAsync(s => s.ProductoId == productoId);
            if (!existe)
                throw new EntityNotFoundException(nameof(Stock), productoId);

            var nombre = entity.Producto?.Nombre ?? $"producto {productoId}";
            throw new BusinessRuleException(
                $"Stock insuficiente para '{nombre}'. No se modificó el stock.");
        }
    }

    public async Task<IEnumerable<Stock>> GetAlertasAsync()
    {
        return await _context.Stocks
            .Include(s => s.Producto)
            .Where(s => s.Activo && s.Cantidad <= s.Producto.StockMinimo)
            .ToListAsync();
    }
}
