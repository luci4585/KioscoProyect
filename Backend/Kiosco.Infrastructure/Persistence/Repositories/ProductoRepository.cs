using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class ProductoRepository : GenericRepository<Producto>, IProductoRepository
{
    public ProductoRepository(KioscoDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<Producto>> GetAllAsync()
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Include(p => p.ProductoProveedores)
            .Where(p => p.Activo)
            .ToListAsync();
    }

    public override async Task<Producto?> GetByIdAsync(int id)
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Include(p => p.ProductoProveedores)
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<IEnumerable<Producto>> GetByRubroAsync(int rubroId)
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Where(p => p.RubroId == rubroId && p.Activo)
            .ToListAsync();
    }

    public async Task<IEnumerable<Producto>> SearchAsync(
        string? nombre,
        string? codigo,
        int? rubroId,
        bool? activo,
        bool? conStock)
    {
        var query = _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Include(p => p.ProductoProveedores)
            .AsQueryable();

        // Estado (RF-016): por defecto solo activos; permite listar dados de baja si se pide.
        if (activo.HasValue)
            query = query.Where(p => p.Activo == activo.Value);
        else
            query = query.Where(p => p.Activo);

        if (!string.IsNullOrWhiteSpace(nombre))
            query = query.Where(p => p.Nombre.Contains(nombre));

        if (!string.IsNullOrWhiteSpace(codigo))
            query = query.Where(p => p.Codigo.Contains(codigo));

        if (rubroId.HasValue)
            query = query.Where(p => p.RubroId == rubroId.Value);

        // Disponibilidad de stock (RF-016).
        if (conStock == true)
            query = query.Where(p => p.Stock != null && p.Stock.Cantidad > 0);
        else if (conStock == false)
            query = query.Where(p => p.Stock == null || p.Stock.Cantidad <= 0);

        return await query.ToListAsync();
    }

    public async Task<IEnumerable<Producto>> GetStockBajoAsync()
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Where(p => p.Activo && p.Stock != null && p.Stock.Cantidad <= p.StockMinimo)
            .ToListAsync();
    }

    public async Task<IEnumerable<Producto>> GetAllIncludingInactiveAsync()
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .Include(p => p.ProductoProveedores)
            .ToListAsync();
    }

    // Sin filtro de estado: el índice único de Codigo aplica a todos los registros.
    public async Task<Producto?> GetByCodigoAsync(string codigo)
    {
        return await _context.Productos
            .Include(p => p.Rubro)
            .Include(p => p.Stock)
            .FirstOrDefaultAsync(p => p.Codigo == codigo);
    }

    public async Task<Producto> CreateConStockAsync(Producto producto, Stock stock)
    {
        // Un solo SaveChanges = una sola transacción: producto y fila de stock
        // se insertan juntos o no se inserta ninguno de los dos.
        producto.FechaCreacion = DateTime.UtcNow;
        stock.Producto = producto;
        stock.FechaCreacion = DateTime.UtcNow;

        await _context.Productos.AddAsync(producto);
        await _context.Stocks.AddAsync(stock);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: "23505",
                ConstraintName: "IX_Productos_Codigo"
            })
        {
            // Carrera entre dos altas con el mismo código: el índice único lo
            // detecta en BD y se traduce al mismo 400 que el chequeo previo.
            throw new BusinessRuleException(
                $"Ya existe un producto con el código '{producto.Codigo}'.");
        }

        return producto;
    }
}
