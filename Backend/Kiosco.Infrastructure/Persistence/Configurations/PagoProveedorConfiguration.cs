using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

/// <summary>
/// Pagos a proveedor (cuenta corriente). Nombre de tabla explícito para no
/// depender de la convención del DbSet.
/// </summary>
public class PagoProveedorConfiguration : IEntityTypeConfiguration<PagoProveedor>
{
    public void Configure(EntityTypeBuilder<PagoProveedor> builder)
    {
        builder.ToTable("PagoProveedores", t =>
        {
            // Integridad de los dos orígenes de pago:
            //   Sistema  → debe tener egreso de caja asociado.
            //   Histórico → no puede tener caja (un pago anterior al sistema
            //               no genera movimientos ficticios).
            t.HasCheckConstraint(
                "CK_PagoProveedores_OrigenCaja",
                "(\"MovimientoCajaId\" IS NULL) = (\"Origen\" = 1)");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Monto).HasColumnType("numeric(18,2)");
        builder.Property(p => p.Referencia).HasMaxLength(50);
        builder.Property(p => p.Observaciones).HasMaxLength(500);
        builder.Property(p => p.Origen)
            .HasColumnType("smallint")
            .HasDefaultValue(OrigenPago.Sistema);

        builder.HasOne(p => p.Proveedor)
            .WithMany(pr => pr.Pagos)
            .HasForeignKey(p => p.ProveedorId);

        // Un pago del sistema = UN egreso de caja (evita el doble descuento
        // por diseño). Los pagos históricos quedan en null y, como en
        // PostgreSQL los NULL no colisionan, el índice único sigue cubriendo
        // a todos los pagos con caja.
        builder.HasOne(p => p.MovimientoCaja)
            .WithMany()
            .HasForeignKey(p => p.MovimientoCajaId)
            .IsRequired(false);

        builder.HasOne(p => p.Usuario)
            .WithMany()
            .HasForeignKey(p => p.UsuarioId);

        builder.HasIndex(p => p.MovimientoCajaId).IsUnique();
        builder.HasIndex(p => new { p.ProveedorId, p.Fecha });
    }
}
