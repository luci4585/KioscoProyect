using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

/// <summary>
/// Historial de movimientos de stock: sólo lectura desde la aplicación
/// (los escritos ocurren junto a cada operación que cambia cantidad).
/// </summary>
public class MovimientoStockConfiguration : IEntityTypeConfiguration<MovimientoStock>
{
    public void Configure(EntityTypeBuilder<MovimientoStock> builder)
    {
        builder.ToTable("MovimientosStock");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.TipoMovimiento).HasMaxLength(20).IsRequired();
        builder.Property(m => m.Origen).HasMaxLength(30).IsRequired();
        builder.Property(m => m.Cantidad).IsRequired();

        // Cantidad siempre positiva: el signo lo da TipoMovimiento (regla real
        // del negocio; verificado que los datos existentes la cumplen).
        builder.HasCheckConstraint("CK_MovimientosStock_CantidadPositiva", "\"Cantidad\" > 0");

        // Histórico: producto y usuario jamás se borran físicamente.
        builder.HasOne(m => m.Producto)
            .WithMany()
            .HasForeignKey(m => m.ProductoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(m => m.Usuario)
            .WithMany()
            .HasForeignKey(m => m.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.ProductoId, m.Fecha });
        builder.HasIndex(m => new { m.Origen, m.OrigenId });
    }
}
