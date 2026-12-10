using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

/// <summary>
/// Unión producto ↔ proveedor (tabla <c>kiosco_schema."ProductoProveedor"</c>)
/// con el precio de compra pactado por proveedor.
/// </summary>
public class ProductoProveedorConfiguration : IEntityTypeConfiguration<ProductoProveedor>
{
    public void Configure(EntityTypeBuilder<ProductoProveedor> builder)
    {
        // Nombre de tabla EXPLÍCITO: la convención usaría el nombre del
        // DbSet (ProductoProveedores) y EF tendría que dropear y recrear la
        // tabla existente (ProductoProveedor), perdiendo las asociaciones.
        builder.ToTable("ProductoProveedor");

        // PK compuesta: conserva los nombres de columna existentes en la BD.
        builder.HasKey(x => new { x.ProductosId, x.ProveedoresId });

        builder.HasOne(x => x.Producto)
            .WithMany(p => p.ProductoProveedores)
            .HasForeignKey(x => x.ProductosId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Proveedor)
            .WithMany(pr => pr.ProductoProveedores)
            .HasForeignKey(x => x.ProveedoresId)
            .OnDelete(DeleteBehavior.Restrict);

        // El PK sólo cubre desde ProductosId y "Nueva compra" consulta por
        // ProveedorId (además de filtrar el precio por par).
        builder.HasIndex(x => x.ProveedoresId);

        builder.Property(x => x.PrecioCompra).HasColumnType("numeric(18,2)");
    }
}
