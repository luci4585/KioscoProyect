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
        builder.Property(p => p.IdempotenciaClave).HasMaxLength(64);
        builder.Property(p => p.MotivoReversion).HasMaxLength(200);
        builder.Property(p => p.Origen)
            .HasColumnType("smallint")
            .HasDefaultValue(OrigenPago.Sistema);

        // Regla real: todo pago tiene importe positivo (lo validan FE y BE).
        // Verificado: 0 violaciones.
        builder.HasCheckConstraint(
            "CK_PagoProveedores_MontoPositivo", "\"Monto\" > 0");

        builder.HasOne(p => p.Proveedor)
            .WithMany(pr => pr.Pagos)
            .HasForeignKey(p => p.ProveedorId)
            .OnDelete(DeleteBehavior.Restrict);

        // Un pago del sistema = UN egreso de caja (evita el doble descuento
        // por diseño). Los pagos históricos quedan en null y, como en
        // PostgreSQL los NULL no colisionan, el índice único sigue cubriendo
        // a todos los pagos con caja.
        builder.HasOne(p => p.MovimientoCaja)
            .WithMany()
            .HasForeignKey(p => p.MovimientoCajaId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Usuario)
            .WithMany()
            .HasForeignKey(p => p.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.MovimientoCajaId).IsUnique();
        builder.HasIndex(p => new { p.ProveedorId, p.Fecha });

        // Idempotencia real: una misma petición (misma clave) no puede
        // registrarse dos veces. Sólo indexa las filas con clave; los pagos
        // sin clave (legacy/API sin cliente idempotente) no colisionan.
        builder.HasIndex(p => p.IdempotenciaClave)
            .IsUnique()
            .HasFilter("\"IdempotenciaClave\" IS NOT NULL")
            .HasDatabaseName("UX_PagoProveedores_IdempotenciaClave");
    }
}
