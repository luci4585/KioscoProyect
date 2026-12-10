using Kiosco.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kiosco.Infrastructure.Persistence.Configurations;

public class CajaConfiguration : IEntityTypeConfiguration<Caja>
{
    public void Configure(EntityTypeBuilder<Caja> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.MontoInicial).HasColumnType("decimal(18,2)");
        builder.Property(c => c.MontoFinal).HasColumnType("decimal(18,2)");
        builder.Property(c => c.Diferencia).HasColumnType("decimal(18,2)");

        // Sólo PUEDE existir UNA caja abierta. El índice es único sobre la
        // columna Abierta y sólo indexa las filas abiertas: como todas las
        // filas del índice valen true, la unicidad obliga a que haya a lo
        // sumo una. (Un índice único sobre Id filtrado por Abierta NO serviría:
        // Id ya es único y no restringe nada.) Las cajas cerradas quedan
        // fuera del índice y pueden ser ilimitadas.
        builder.HasIndex(c => c.Abierta)
            .IsUnique()
            .HasFilter("\"Abierta\" = true")
            .HasDatabaseName("UX_Cajas_UnaAbierta");

        builder.HasOne(c => c.UsuarioApertura)
            .WithMany()
            .HasForeignKey(c => c.UsuarioAperturaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.UsuarioCierre)
            .WithMany()
            .HasForeignKey(c => c.UsuarioCierreId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
