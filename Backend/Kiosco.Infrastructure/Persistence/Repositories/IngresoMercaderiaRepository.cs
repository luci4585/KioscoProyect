using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class IngresoMercaderiaRepository : GenericRepository<IngresoMercaderia>, IIngresoMercaderiaRepository
{
    public IngresoMercaderiaRepository(KioscoDbContext context) : base(context)
    {
    }

    public override async Task<IEnumerable<IngresoMercaderia>> GetAllAsync()
    {
        // Detalles + Producto: el listado los incluye para que la búsqueda
        // por producto del frontend pueda comparar contra algo (el DTO ya
        // tenía el campo `detalles`; antes venía vacío).
        return await _context.IngresosMercaderia
            .Include(im => im.Proveedor)
            .Include(im => im.Detalles)
                .ThenInclude(d => d.Producto)
            .OrderByDescending(im => im.Fecha)
            .ToListAsync();
    }

    public async Task<IngresoMercaderia?> GetWithDetailsAsync(int id)
    {
        return await _context.IngresosMercaderia
            .Include(im => im.Proveedor)
            .Include(im => im.Detalles)
                .ThenInclude(d => d.Producto)
            .FirstOrDefaultAsync(im => im.Id == id);
    }

    public async Task<IEnumerable<IngresoMercaderia>> GetByProveedorAsync(int proveedorId)
    {
        // Detalles incluidos: la cuenta corriente calcula el total de cada
        // compra (Σ cantidad × costo unitario).
        return await _context.IngresosMercaderia
            .Include(im => im.Proveedor)
            .Include(im => im.Detalles)
            .Where(im => im.ProveedorId == proveedorId)
            .OrderByDescending(im => im.Fecha)
            .ToListAsync();
    }

    public async Task<IEnumerable<IngresoMercaderia>> GetByRangoFechasAsync(DateTime desde, DateTime hasta)
    {
        return await _context.IngresosMercaderia
            .Include(im => im.Proveedor)
            .Include(im => im.Detalles)
                .ThenInclude(d => d.Producto)
            .Where(im => im.Fecha >= desde && im.Fecha <= hasta)
            .OrderByDescending(im => im.Fecha)
            .ToListAsync();
    }

    /// <summary>
    /// Anulación atómica de una compra. La transacción y el bloqueo viven
    /// acá porque Kiosco.Application no referencia EF Core (arquitectura
    /// hexagonal del proyecto): la capa de aplicación sólo decide QUÉ se
    /// anula y aquí se garantiza que se haga todo o nada.
    ///
    /// Sólo se usa bloqueo/transacción en proveedores relacionales; las
    /// pruebas unitarias corren sobre EF InMemory, que no los soporta.
    /// </summary>
    public async Task AnularConReversionAsync(
        int ingresoId, string? motivo, IReadOnlyDictionary<int, int> cantidadesARevertir)
    {
        var relacional = _context.Database.IsRelational();
        await using var transaccion =
            relacional ? await _context.Database.BeginTransactionAsync() : null;

        // El servicio ya hizo una lectura de existencia antes de entrar al
        // repositorio. Quitar esa entidad del ChangeTracker es importante:
        // en una carrera concurrente, EF podría devolverla desde el identity
        // map con Anulada=false aunque SELECT FOR UPDATE ya haya esperado y
        // leído la versión comprometida por la otra anulación.
        var previamenteLeida = _context.ChangeTracker
            .Entries<IngresoMercaderia>()
            .FirstOrDefault(e => e.Entity.Id == ingresoId);
        if (previamenteLeida != null)
            previamenteLeida.State = EntityState.Detached;

        // 1) Bloqueo de la fila de la compra: serializa dos anulaciones
        //    concurrentes de la MISMA compra (evita revertir dos veces).
        var ingreso = await CargarCompraParaAnular(ingresoId);
        if (ingreso == null)
            throw new EntityNotFoundException(nameof(IngresoMercaderia), ingresoId);
        if (ingreso.Anulada)
            throw new BusinessRuleException("La compra ya está anulada.");

        // 2) Bloqueo de las filas de stock en orden determinístico
        //    (ProductoId ascendente) para evitar interbloqueos entre
        //    operaciones que tocan el mismo conjunto de productos.
        var productos = cantidadesARevertir.Keys.OrderBy(x => x).ToArray();
        var stocks = await CargarStockBloqueado(productos);
        var stockPorProducto = stocks.ToDictionary(s => s.ProductoId);

        // 3) Chequeo de disponibilidad ANTES de escribir nada: si falta stock
        //    en un solo producto, se aborta toda la operación (sin reversión
        //    parcial y sin stock negativo).
        var faltantes = new List<(int ProductoId, int Requerido, int Disponible)>();
        foreach (var par in cantidadesARevertir)
        {
            var disponible = stockPorProducto.TryGetValue(par.Key, out var stock)
                ? stock.Cantidad
                : 0;
            if (disponible < par.Value)
                faltantes.Add((par.Key, par.Value, disponible));
        }

        if (faltantes.Count > 0)
        {
            var detalle = await DescribirProductos(faltantes);
            throw new BusinessRuleException(
                "No hay stock suficiente para anular la compra; no se modificó nada. " + detalle);
        }

        // 4) Reversión de stock: el ingreso original SUMÓ estas unidades,
        //    por lo que anularlo las RESTA del stock global del producto.
        foreach (var par in cantidadesARevertir)
            stockPorProducto[par.Key].Cantidad -= par.Value;

        // 4b) Historial: la reposición queda registrada como fila propia
        //     vinculada a la compra anulada (la fila original se conserva).
        foreach (var par in cantidadesARevertir)
        {
            await _context.MovimientosStock.AddAsync(new MovimientoStock
            {
                ProductoId = par.Key,
                TipoMovimiento = "Egreso",
                Cantidad = par.Value,
                Fecha = DateTime.UtcNow,
                Origen = "AnulacionCompra",
                OrigenId = ingreso.Id
            });
        }

        // 5) Estado de la compra: se conservan todos los datos originales.
        ingreso.Anulada = true;
        ingreso.FechaAnulacion = DateTime.UtcNow;
        ingreso.FechaModificacion = ingreso.FechaAnulacion;
        ingreso.MotivoAnulacion = string.IsNullOrWhiteSpace(motivo)
            ? null
            : motivo.Trim();

        // Attach sólo el agregado principal como modificado; no se reemplazan
        // ni se eliminan detalles, aplicaciones, pagos o datos de la compra.
        _context.IngresosMercaderia.Attach(ingreso);
        var ingresoEntry = _context.Entry(ingreso);
        ingresoEntry.Property(i => i.Anulada).IsModified = true;
        ingresoEntry.Property(i => i.FechaAnulacion).IsModified = true;
        ingresoEntry.Property(i => i.FechaModificacion).IsModified = true;
        ingresoEntry.Property(i => i.MotivoAnulacion).IsModified = true;

        await _context.SaveChangesAsync();

        // Commit: si algo falló antes, el dispose de la transacción revierte
        // todo (no puede quedar la compra anulada sin reversión de stock).
        if (transaccion != null)
            await transaccion.CommitAsync();
    }

    /// <summary>
    /// Alta atómica: la compra, sus detalles y el stock se escriben dentro de
    /// una sola transacción. El bloqueo ordenado de stocks evita la carrera en
    /// que dos compras concurrentes crean dos filas para el mismo producto
    /// (índice único ProductoId) y dejan la compra insertada sin stock.
    /// La deuda del proveedor NO se persiste: se deriva de las compras vigentes.
    /// </summary>
    public async Task<IngresoMercaderia> CrearConStockAsync(
        IngresoMercaderia ingreso, IReadOnlyDictionary<int, int> incrementos)
    {
        var relacional = _context.Database.IsRelational();
        await using var transaccion =
            relacional ? await _context.Database.BeginTransactionAsync() : null;

        var productos = incrementos.Keys.OrderBy(x => x).ToArray();
        var stocks = await CargarStockBloqueado(productos);
        var porProducto = stocks.ToDictionary(s => s.ProductoId);

        ingreso.FechaCreacion = DateTime.UtcNow;
        await _context.IngresosMercaderia.AddAsync(ingreso);
        await _context.SaveChangesAsync();

        foreach (var par in incrementos)
        {
            if (porProducto.TryGetValue(par.Key, out var stock))
            {
                stock.Cantidad += par.Value;
                stock.FechaModificacion = DateTime.UtcNow;
            }
            else
            {
                await _context.Stocks.AddAsync(new Stock
                {
                    ProductoId = par.Key,
                    Cantidad = par.Value,
                    FechaCreacion = DateTime.UtcNow
                });
            }
        }

        // Historial de stock: una fila por producto (agrupado), vinculada a
        // la compra que lo originó. Se escribe en la misma transacción.
        foreach (var par in incrementos)
        {
            await _context.MovimientosStock.AddAsync(new MovimientoStock
            {
                ProductoId = par.Key,
                TipoMovimiento = "Ingreso",
                Cantidad = par.Value,
                Fecha = ingreso.Fecha,
                Origen = "Compra",
                OrigenId = ingreso.Id
            });
        }

        await _context.SaveChangesAsync();
        if (transaccion != null)
            await transaccion.CommitAsync();

        return ingreso;
    }

    /// <summary>Compra bloqueada (FOR UPDATE) para anularla.</summary>
    private Task<IngresoMercaderia?> CargarCompraParaAnular(int ingresoId) =>
        _context.Database.IsRelational()
            ? _context.IngresosMercaderia
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""IngresosMercaderia""
WHERE ""Id"" = {ingresoId}
FOR UPDATE")
                .FirstOrDefaultAsync()
            : _context.IngresosMercaderia
                .FirstOrDefaultAsync(i => i.Id == ingresoId);

    /// <summary>Stocks bloqueados (FOR UPDATE) en orden de producto.</summary>
    private Task<List<Stock>> CargarStockBloqueado(int[] productoIds) =>
        _context.Database.IsRelational()
            ? _context.Stocks
                .FromSqlInterpolated($@"
SELECT * FROM kiosco_schema.""Stocks""
WHERE ""ProductoId"" = ANY({productoIds})
ORDER BY ""ProductoId""
FOR UPDATE")
                .ToListAsync()
            : _context.Stocks
                .Where(s => productoIds.Contains(s.ProductoId))
                .OrderBy(s => s.ProductoId)
                .ToListAsync();

    /// <summary>Mensaje con nombre de producto para cada faltante de stock.</summary>
    private async Task<string> DescribirProductos(IReadOnlyList<(int ProductoId, int Requerido, int Disponible)> faltantes)
    {
        var ids = faltantes.Select(f => f.ProductoId).Distinct().ToArray();
        var productos = await _context.Productos
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Nombre);

        return string.Join("; ", faltantes.Select(f =>
        {
            var nombre = productos.TryGetValue(f.ProductoId, out var n) ? n : $"#{f.ProductoId}";
            return $"'{nombre}': se requieren {f.Requerido} y hay {f.Disponible}";
        }));
    }
}
