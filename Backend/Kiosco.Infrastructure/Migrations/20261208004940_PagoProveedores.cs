using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PagoProveedores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PagoProveedores",
                schema: "kiosco_schema",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ProveedorId = table.Column<int>(type: "integer", nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MovimientoCajaId = table.Column<int>(type: "integer", nullable: false),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    Referencia = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Observaciones = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaModificacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagoProveedores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                        column: x => x.MovimientoCajaId,
                        principalSchema: "kiosco_schema",
                        principalTable: "MovimientosCaja",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PagoProveedores_Proveedores_ProveedorId",
                        column: x => x.ProveedorId,
                        principalSchema: "kiosco_schema",
                        principalTable: "Proveedores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PagoProveedores_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "kiosco_schema",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PagoProveedorAplicaciones",
                schema: "kiosco_schema",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PagoProveedorId = table.Column<int>(type: "integer", nullable: false),
                    IngresoMercaderiaId = table.Column<int>(type: "integer", nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagoProveedorAplicaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagoProveedorAplicaciones_IngresosMercaderia_IngresoMercade~",
                        column: x => x.IngresoMercaderiaId,
                        principalSchema: "kiosco_schema",
                        principalTable: "IngresosMercaderia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PagoProveedorAplicaciones_PagoProveedores_PagoProveedorId",
                        column: x => x.PagoProveedorId,
                        principalSchema: "kiosco_schema",
                        principalTable: "PagoProveedores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PagoProveedorAplicaciones_IngresoMercaderiaId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "IngresoMercaderiaId");

            migrationBuilder.CreateIndex(
                name: "IX_PagoProveedorAplicaciones_PagoProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "PagoProveedorId");

            migrationBuilder.CreateIndex(
                name: "IX_PagoProveedores_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "MovimientoCajaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PagoProveedores_ProveedorId_Fecha",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                columns: new[] { "ProveedorId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_PagoProveedores_UsuarioId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PagoProveedorAplicaciones",
                schema: "kiosco_schema");

            migrationBuilder.DropTable(
                name: "PagoProveedores",
                schema: "kiosco_schema");
        }
    }
}
