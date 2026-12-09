using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PagoHistoricos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.AlterColumn<int>(
                name: "MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<short>(
                name: "Origen",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PagoProveedores_OrigenCaja",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                sql: "(\"MovimientoCajaId\" IS NULL) = (\"Origen\" = 1)");

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "MovimientoCajaId",
                principalSchema: "kiosco_schema",
                principalTable: "MovimientosCaja",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PagoProveedores_OrigenCaja",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropColumn(
                name: "Origen",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.AlterColumn<int>(
                name: "MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "MovimientoCajaId",
                principalSchema: "kiosco_schema",
                principalTable: "MovimientosCaja",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
