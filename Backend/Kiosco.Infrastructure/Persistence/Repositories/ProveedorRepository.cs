using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;
using Kiosco.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Kiosco.Infrastructure.Persistence.Repositories;

public class ProveedorRepository : GenericRepository<Proveedor>, IProveedorRepository
{
    public ProveedorRepository(KioscoDbContext context) : base(context)
    {
    }

    // Sin filtro de estado: la unicidad de CUIT aplica también a los dados de
    // baja (si no, reactivar un proveedor duplicaba la cuenta corriente).
    public async Task<Proveedor?> GetByCuitAsync(string cuit)
    {
        return await _context.Proveedores
            .FirstOrDefaultAsync(p => p.Cuit == cuit);
    }

    public async Task<IEnumerable<Proveedor>> GetAllIncludingInactiveAsync()
    {
        return await _context.Proveedores.ToListAsync();
    }

    // Carrera entre dos altas/ediciones con el mismo CUIT: el índice único lo
    // detecta en BD y se traduce al mismo 400 que el chequeo previo del
    // servicio (en EF InMemory nunca se produce, que es donde corren las
    // pruebas unitarias).
    public override async Task<Proveedor> CreateAsync(Proveedor entity)
    {
        try
        {
            return await base.CreateAsync(entity);
        }
        catch (DbUpdateException ex) when (EsCuitDuplicado(ex))
        {
            throw new BusinessRuleException(
                $"Ya existe un proveedor con el CUIT '{entity.Cuit}'.");
        }
    }

    public override async Task UpdateAsync(Proveedor entity)
    {
        try
        {
            await base.UpdateAsync(entity);
        }
        catch (DbUpdateException ex) when (EsCuitDuplicado(ex))
        {
            throw new BusinessRuleException(
                $"Ya existe un proveedor con el CUIT '{entity.Cuit}'.");
        }
    }

    private static bool EsCuitDuplicado(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: "23505", ConstraintName: "IX_Proveedores_Cuit" };

    public async Task<IEnumerable<Proveedor>> SearchAsync(string? razonSocial, string? cuit, bool? activo = null)
    {
        var query = activo.HasValue
            ? _context.Proveedores.Where(p => p.Activo == activo.Value)
            : _context.Proveedores.Where(p => p.Activo);

        if (!string.IsNullOrWhiteSpace(razonSocial))
            query = query.Where(p => p.RazonSocial.Contains(razonSocial));

        if (!string.IsNullOrWhiteSpace(cuit))
            query = query.Where(p => p.Cuit != null && p.Cuit.Contains(cuit));

        return await query.ToListAsync();
    }
}
