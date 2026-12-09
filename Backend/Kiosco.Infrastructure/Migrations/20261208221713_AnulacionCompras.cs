using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AnulacionCompras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Anulada",
                schema: "kiosco_schema",
                table: "IngresosMercaderia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAnulacion",
                schema: "kiosco_schema",
                table: "IngresosMercaderia",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                schema: "kiosco_schema",
                table: "IngresosMercaderia",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Anulada",
                schema: "kiosco_schema",
                table: "IngresosMercaderia");

            migrationBuilder.DropColumn(
                name: "FechaAnulacion",
                schema: "kiosco_schema",
                table: "IngresosMercaderia");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                schema: "kiosco_schema",
                table: "IngresosMercaderia");
        }
    }
}
