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
        builder.Property(a => a.IdempotenciaClave).HasMaxLength(64);

        // Regla real: toda aplicación tiene importe positivo (lo validan FE y
        // BE). Verificado: 0 violaciones. No se agrega un techo "aplicación ≤
        // pago" para no bloquear pagos parciales legítimos ni históricos.
        builder.HasCheckConstraint(
            "CK_PagoProveedorAplicaciones_MontoPositivo", "\"Monto\" > 0");

        // Idempotencia de las aplicaciones: un reintento con la misma clave
        // no crea una segunda fila. Sólo indexa filas con clave; dos
        // aplicaciones parciales legítimas con el mismo monto usan claves
        // distintas y por eso NO requieren unicidad sobre (pago, compra, monto).
        builder.HasIndex(a => a.IdempotenciaClave)
            .IsUnique()
            .HasFilter("\"IdempotenciaClave\" IS NOT NULL")
            .HasDatabaseName("UX_PagoProveedorAplicaciones_IdempotenciaClave");

        builder.HasOne(a => a.PagoProveedor)
            .WithMany(p => p.Aplicaciones)
            .HasForeignKey(a => a.PagoProveedorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.IngresoMercaderia)
            .WithMany(i => i.Aplicaciones)
            .HasForeignKey(a => a.IngresoMercaderiaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Consultas de cuenta corriente: pagos por compra.
        builder.HasIndex(a => a.IngresoMercaderiaId);
    }
}
