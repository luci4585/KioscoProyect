using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProteccionesIntegridad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_PagoProveedores_IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "IdempotenciaClave",
                unique: true,
                filter: "\"IdempotenciaClave\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PagoProveedorAplicaciones_IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "IdempotenciaClave",
                unique: true,
                filter: "\"IdempotenciaClave\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Cajas_UnaAbierta",
                schema: "kiosco_schema",
                table: "Cajas",
                column: "Abierta",
                unique: true,
                filter: "\"Abierta\" = true");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PagoProveedores_IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropIndex(
                name: "UX_PagoProveedorAplicaciones_IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropIndex(
                name: "UX_Cajas_UnaAbierta",
                schema: "kiosco_schema",
                table: "Cajas");

            migrationBuilder.DropColumn(
                name: "IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropColumn(
                name: "IdempotenciaClave",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");
        }
    }
}
