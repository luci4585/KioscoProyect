using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

/// <summary>
/// Aplicación de un pago contra una compra (conciliación). Un pago puede
/// repartirse entre varias compras; la parte no aplicada queda como crédito.
/// </summary>
public class PagoProveedorAplicacionConfiguration : IEntityTypeConfiguration<PagoProveedorAplicacion>
{
    public void Configure(EntityTypeBuilder<PagoProveedorAplicacion> builder)
    {
        builder.ToTable("PagoProveedorAplicaciones");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Monto).HasColumnType("numeric(18,2)");

        builder.HasOne(a => a.PagoProveedor)
            .WithMany(p => p.Aplicaciones)
            .HasForeignKey(a => a.PagoProveedorId);

        builder.HasOne(a => a.IngresoMercaderia)
            .WithMany(i => i.Aplicaciones)
            .HasForeignKey(a => a.IngresoMercaderiaId);

        // Consultas de cuenta corriente: pagos por compra.
        builder.HasIndex(a => a.IngresoMercaderiaId);
    }
}
