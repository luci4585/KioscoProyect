using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <summary>
    /// Retiro del módulo Clientes SIN eliminación física.
    ///
    /// Decisión del responsable: el módulo Clientes queda retirado de la
    /// aplicación, pero su información histórica se conserva en PostgreSQL.
    /// Por eso esta migración NO elimina la tabla <c>Clientes</c>, ni la columna
    /// <c>Ventas.ClienteId</c>, ni su clave foránea o índice, ni modifica ventas.
    ///
    /// La única operación es desactivar (baja lógica, convención del proyecto) el
    /// permiso 17 <c>clientes.gestionar</c>, para que deje de ser funcional. La
    /// fila del permiso y sus <c>RolPermisos</c> se conservan.
    /// </summary>
    /// <inheritdoc />
    public partial class EliminarModuloClientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Baja lógica del permiso del módulo retirado. El filtro por Codigo
            // evita afectar cualquier otro permiso si el Id cambiara.
            migrationBuilder.Sql(
                "UPDATE \"kiosco_schema\".\"Permisos\" SET \"Activo\" = false " +
                "WHERE \"Id\" = 17 AND \"Codigo\" = 'clientes.gestionar';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin operaciones: no se recrean tablas, no se altera información.
            // Revertir la baja lógica del permiso, si fuera necesario, se hace
            // manualmente y de forma explícita.
        }
    }
}
