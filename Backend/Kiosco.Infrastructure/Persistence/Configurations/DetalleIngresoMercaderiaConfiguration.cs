using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

public class DetalleIngresoMercaderiaConfiguration : IEntityTypeConfiguration<DetalleIngresoMercaderia>
{
    public void Configure(EntityTypeBuilder<DetalleIngresoMercaderia> builder)
    {
        builder.HasKey(dim => dim.Id);
        builder.Property(dim => dim.CostoUnitario).HasColumnType("decimal(18,2)");

        // Reglas reales: cantidad y costo unitario siempre positivos
        // (las validan FE y BE). Verificado: 0 violaciones.
        builder.HasCheckConstraint(
            "CK_DetallesIngreso_CantidadPositiva", "\"Cantidad\" > 0");
        builder.HasCheckConstraint(
            "CK_DetallesIngreso_CostoUnitarioPositivo", "\"CostoUnitario\" > 0");

        // Histórico de la compra: nunca se borra en cascade.
        builder.HasOne(dim => dim.IngresoMercaderia)
            .WithMany(im => im.Detalles)
            .HasForeignKey(dim => dim.IngresoMercaderiaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(dim => dim.Producto)
            .WithMany(p => p.DetallesIngreso)
            .HasForeignKey(dim => dim.ProductoId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
