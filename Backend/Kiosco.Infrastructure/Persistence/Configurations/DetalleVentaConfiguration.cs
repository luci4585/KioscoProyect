using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

public class DetalleVentaConfiguration : IEntityTypeConfiguration<DetalleVenta>
{
    public void Configure(EntityTypeBuilder<DetalleVenta> builder)
    {
        builder.HasKey(dv => dv.Id);
        builder.Property(dv => dv.PrecioUnitario).HasColumnType("decimal(18,2)");
        builder.Property(dv => dv.Subtotal).HasColumnType("decimal(18,2)");

        // Regla real: todo detalle de venta tiene cantidad positiva
        // (la validan FE y BE). Verificado: 0 violaciones.
        builder.HasCheckConstraint(
            "CK_DetallesVenta_CantidadPositiva", "\"Cantidad\" > 0");

        // Histórico de la venta: nunca se borra en cascade.
        builder.HasOne(dv => dv.Venta)
            .WithMany(v => v.DetallesVenta)
            .HasForeignKey(dv => dv.VentaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(dv => dv.Producto)
            .WithMany(p => p.DetallesVenta)
            .HasForeignKey(dv => dv.ProductoId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
