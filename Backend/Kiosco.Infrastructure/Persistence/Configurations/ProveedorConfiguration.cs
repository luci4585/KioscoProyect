using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

public class ProveedorConfiguration : IEntityTypeConfiguration<Proveedor>
{
    public void Configure(EntityTypeBuilder<Proveedor> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.RazonSocial).IsRequired().HasMaxLength(150);
        builder.Property(p => p.Cuit).HasMaxLength(11);
        builder.Property(p => p.Telefono).HasMaxLength(20);
        builder.Property(p => p.Email).HasMaxLength(150);
        builder.Property(p => p.Direccion).HasMaxLength(200);

        // CUIT normalizado (sólo dígitos, lo garantiza el servicio) único
        // ENTRE ACTIVOS E INACTIVOS: si no, dar de baja un proveedor y
        // crear otro con el mismo CUIT partiría la cuenta corriente.
        // PostgreSQL permite varios NULL (campo opcional).
        builder.HasIndex(p => p.Cuit).IsUnique();
    }
}
