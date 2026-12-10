using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Kiosco.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IntegridadHistorialReversion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DetallesIngresoMercaderia_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesIngresoMercaderia_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesVenta_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesVenta");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesVenta_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "DetallesVenta");

            migrationBuilder.DropForeignKey(
                name: "FK_IngresosMercaderia_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "IngresosMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Cajas_CajaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedorAplicaciones_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedorAplicaciones_PagoProveedores_PagoProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductoProveedor_Productos_ProductosId",
                schema: "kiosco_schema",
                table: "ProductoProveedor");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductoProveedor_Proveedores_ProveedoresId",
                schema: "kiosco_schema",
                table: "ProductoProveedor");

            migrationBuilder.DropForeignKey(
                name: "FK_Productos_Rubros_RubroId",
                schema: "kiosco_schema",
                table: "Productos");

            migrationBuilder.DropForeignKey(
                name: "FK_RolPermisos_Permisos_PermisoId",
                schema: "kiosco_schema",
                table: "RolPermisos");

            migrationBuilder.DropForeignKey(
                name: "FK_RolPermisos_Roles_RolId",
                schema: "kiosco_schema",
                table: "RolPermisos");

            migrationBuilder.DropForeignKey(
                name: "FK_Stocks_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "Stocks");

            migrationBuilder.DropForeignKey(
                name: "FK_Usuarios_Roles_RolId",
                schema: "kiosco_schema",
                table: "Usuarios");

            migrationBuilder.DropForeignKey(
                name: "FK_Ventas_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "Ventas");

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaReversion",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoReversion",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Revertida",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MovimientosStock",
                schema: "kiosco_schema",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductoId = table.Column<int>(type: "integer", nullable: false),
                    TipoMovimiento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Cantidad = table.Column<int>(type: "integer", nullable: false),
                    Fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Origen = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    OrigenId = table.Column<int>(type: "integer", nullable: true),
                    UsuarioId = table.Column<int>(type: "integer", nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaModificacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosStock", x => x.Id);
                    table.CheckConstraint("CK_MovimientosStock_CantidadPositiva", "\"Cantidad\" > 0");
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalSchema: "kiosco_schema",
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "kiosco_schema",
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Stocks_CantidadNoNegativa",
                schema: "kiosco_schema",
                table: "Stocks",
                sql: "\"Cantidad\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_Proveedores_Cuit",
                schema: "kiosco_schema",
                table: "Proveedores",
                column: "Cuit",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PagoProveedores_MontoPositivo",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                sql: "\"Monto\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PagoProveedorAplicaciones_MontoPositivo",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                sql: "\"Monto\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MovimientosCaja_MontoPositivo",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                sql: "\"Monto\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DetallesVenta_CantidadPositiva",
                schema: "kiosco_schema",
                table: "DetallesVenta",
                sql: "\"Cantidad\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DetallesIngreso_CantidadPositiva",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                sql: "\"Cantidad\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DetallesIngreso_CostoUnitarioPositivo",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                sql: "\"CostoUnitario\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_Origen_OrigenId",
                schema: "kiosco_schema",
                table: "MovimientosStock",
                columns: new[] { "Origen", "OrigenId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_ProductoId_Fecha",
                schema: "kiosco_schema",
                table: "MovimientosStock",
                columns: new[] { "ProductoId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_UsuarioId",
                schema: "kiosco_schema",
                table: "MovimientosStock",
                column: "UsuarioId");

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesIngresoMercaderia_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                column: "IngresoMercaderiaId",
                principalSchema: "kiosco_schema",
                principalTable: "IngresosMercaderia",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesIngresoMercaderia_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesVenta_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesVenta",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesVenta_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "DetallesVenta",
                column: "VentaId",
                principalSchema: "kiosco_schema",
                principalTable: "Ventas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_IngresosMercaderia_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "IngresosMercaderia",
                column: "ProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Cajas_CajaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "CajaId",
                principalSchema: "kiosco_schema",
                principalTable: "Cajas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "VentaId",
                principalSchema: "kiosco_schema",
                principalTable: "Ventas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedorAplicaciones_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "IngresoMercaderiaId",
                principalSchema: "kiosco_schema",
                principalTable: "IngresosMercaderia",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedorAplicaciones_PagoProveedores_PagoProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "PagoProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "PagoProveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "MovimientoCajaId",
                principalSchema: "kiosco_schema",
                principalTable: "MovimientosCaja",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "ProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductoProveedor_Productos_ProductosId",
                schema: "kiosco_schema",
                table: "ProductoProveedor",
                column: "ProductosId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductoProveedor_Proveedores_ProveedoresId",
                schema: "kiosco_schema",
                table: "ProductoProveedor",
                column: "ProveedoresId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Productos_Rubros_RubroId",
                schema: "kiosco_schema",
                table: "Productos",
                column: "RubroId",
                principalSchema: "kiosco_schema",
                principalTable: "Rubros",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RolPermisos_Permisos_PermisoId",
                schema: "kiosco_schema",
                table: "RolPermisos",
                column: "PermisoId",
                principalSchema: "kiosco_schema",
                principalTable: "Permisos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RolPermisos_Roles_RolId",
                schema: "kiosco_schema",
                table: "RolPermisos",
                column: "RolId",
                principalSchema: "kiosco_schema",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Stocks_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "Stocks",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Usuarios_Roles_RolId",
                schema: "kiosco_schema",
                table: "Usuarios",
                column: "RolId",
                principalSchema: "kiosco_schema",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Ventas_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "Ventas",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // ── Backfill del historial de stock (datos reales de producción) ──
            // Inventario de apertura (lo que sobra al descontar las operaciones
            // vigentes) + cada compra, venta y anulación existente. Con estas
            // filas, Σ(Ingresos) − Σ(Egresos) por producto reconstruye
            // EXACTAMENTE el stock almacenado. Las anulaciones aportan su fila
            // original y su compensadora (netean cero, como en la realidad).
            // Si la tabla ya tuviera filas, no se vuelve a rellenar.

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT s.""ProductoId"", 'Ingreso',
       s.""Cantidad"" - COALESCE(iv.q, 0) + COALESCE(vv.q, 0),
       CASE WHEN s.""FechaCreacion"" > TIMESTAMP WITH TIME ZONE '2000-01-01 UTC'
            THEN s.""FechaCreacion"" ELSE p.""FechaCreacion"" END,
       'Apertura', NULL, NULL, true, NOW()
FROM kiosco_schema.""Stocks"" s
JOIN kiosco_schema.""Productos"" p ON p.""Id"" = s.""ProductoId""
LEFT JOIN (
    SELECT d.""ProductoId"" AS pid, SUM(d.""Cantidad"") AS q
    FROM kiosco_schema.""DetallesIngresoMercaderia"" d
    JOIN kiosco_schema.""IngresosMercaderia"" i ON i.""Id"" = d.""IngresoMercaderiaId""
    WHERE i.""Anulada"" = false GROUP BY 1
) iv ON iv.pid = s.""ProductoId""
LEFT JOIN (
    SELECT d.""ProductoId"" AS pid, SUM(d.""Cantidad"") AS q
    FROM kiosco_schema.""DetallesVenta"" d
    JOIN kiosco_schema.""Ventas"" v ON v.""Id"" = d.""VentaId""
    WHERE v.""Anulada"" = false GROUP BY 1
) vv ON vv.pid = s.""ProductoId""
WHERE s.""Cantidad"" - COALESCE(iv.q, 0) + COALESCE(vv.q, 0) > 0
  AND NOT EXISTS (SELECT 1 FROM kiosco_schema.""MovimientosStock"");");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Ingreso', SUM(d.""Cantidad""), i.""Fecha"", 'Compra', i.""Id"", NULL, true, NOW()
FROM kiosco_schema.""DetallesIngresoMercaderia"" d
JOIN kiosco_schema.""IngresosMercaderia"" i ON i.""Id"" = d.""IngresoMercaderiaId""
WHERE i.""Anulada"" = false
GROUP BY d.""ProductoId"", i.""Id"", i.""Fecha"";");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Ingreso', SUM(d.""Cantidad""), i.""Fecha"", 'Compra', i.""Id"", NULL, true, NOW()
FROM kiosco_schema.""DetallesIngresoMercaderia"" d
JOIN kiosco_schema.""IngresosMercaderia"" i ON i.""Id"" = d.""IngresoMercaderiaId""
WHERE i.""Anulada"" = true
GROUP BY d.""ProductoId"", i.""Id"", i.""Fecha"";");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Egreso', SUM(d.""Cantidad""), COALESCE(i.""FechaAnulacion"", i.""Fecha""), 'AnulacionCompra', i.""Id"", NULL, true, NOW()
FROM kiosco_schema.""DetallesIngresoMercaderia"" d
JOIN kiosco_schema.""IngresosMercaderia"" i ON i.""Id"" = d.""IngresoMercaderiaId""
WHERE i.""Anulada"" = true
GROUP BY d.""ProductoId"", i.""Id"", COALESCE(i.""FechaAnulacion"", i.""Fecha"");");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Egreso', SUM(d.""Cantidad""), v.""Fecha"", 'Venta', v.""Id"", v.""UsuarioId"", true, NOW()
FROM kiosco_schema.""DetallesVenta"" d
JOIN kiosco_schema.""Ventas"" v ON v.""Id"" = d.""VentaId""
WHERE v.""Anulada"" = false
GROUP BY d.""ProductoId"", v.""Id"", v.""Fecha"", v.""UsuarioId"";");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Egreso', SUM(d.""Cantidad""), v.""Fecha"", 'Venta', v.""Id"", v.""UsuarioId"", true, NOW()
FROM kiosco_schema.""DetallesVenta"" d
JOIN kiosco_schema.""Ventas"" v ON v.""Id"" = d.""VentaId""
WHERE v.""Anulada"" = true
GROUP BY d.""ProductoId"", v.""Id"", v.""Fecha"", v.""UsuarioId"";");

            migrationBuilder.Sql(@"
INSERT INTO kiosco_schema.""MovimientosStock""
    (""ProductoId"", ""TipoMovimiento"", ""Cantidad"", ""Fecha"", ""Origen"", ""OrigenId"", ""UsuarioId"", ""Activo"", ""FechaCreacion"")
SELECT d.""ProductoId"", 'Ingreso', SUM(d.""Cantidad""),
       COALESCE(v.""FechaModificacion"", v.""Fecha""), 'AnulacionVenta', v.""Id"", NULL, true, NOW()
FROM kiosco_schema.""DetallesVenta"" d
JOIN kiosco_schema.""Ventas"" v ON v.""Id"" = d.""VentaId""
WHERE v.""Anulada"" = true
GROUP BY d.""ProductoId"", v.""Id"", v.""Fecha"", v.""FechaModificacion"";");

            // Verificación final (guarda): el historial reconstruido debe igualar
            // Stocks.Cantidad para TODOS los productos. Si no cuadra (p. ej. por
            // ajustes manuales de egreso anteriores al historial, no reconstruibles),
            // se aborta la transacción completa: no se inventa ningún movimiento y
            // no queda nada a medias. Ver docs/DESPLIEGUE_RENDER.md.
            migrationBuilder.Sql(@"
DO $$
DECLARE
    v_cantidad integer;
BEGIN
    SELECT COUNT(*) INTO v_cantidad
    FROM (
        SELECT s.""ProductoId""
        FROM kiosco_schema.""Stocks"" s
        LEFT JOIN (
            SELECT ""ProductoId"" AS pid,
                   SUM(CASE WHEN ""TipoMovimiento"" = 'Ingreso' THEN ""Cantidad"" ELSE -""Cantidad"" END) AS saldo
            FROM kiosco_schema.""MovimientosStock"" GROUP BY 1
        ) m ON m.pid = s.""ProductoId""
        WHERE COALESCE(m.saldo, 0) <> s.""Cantidad""
        UNION ALL
        SELECT m.pid
        FROM (
            SELECT ""ProductoId"" AS pid
            FROM kiosco_schema.""MovimientosStock"" GROUP BY 1
        ) m
        WHERE NOT EXISTS (SELECT 1 FROM kiosco_schema.""Stocks"" s WHERE s.""ProductoId"" = m.pid)
    ) desbalances;

    IF v_cantidad > 0 THEN
        RAISE EXCEPTION 'MovimientosStock no cuadra con Stocks en % producto(s); migracion abortada sin cambios', v_cantidad;
    END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DetallesIngresoMercaderia_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesIngresoMercaderia_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesVenta_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesVenta");

            migrationBuilder.DropForeignKey(
                name: "FK_DetallesVenta_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "DetallesVenta");

            migrationBuilder.DropForeignKey(
                name: "FK_IngresosMercaderia_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "IngresosMercaderia");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Cajas_CajaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_MovimientosCaja_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedorAplicaciones_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedorAplicaciones_PagoProveedores_PagoProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_PagoProveedores_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductoProveedor_Productos_ProductosId",
                schema: "kiosco_schema",
                table: "ProductoProveedor");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductoProveedor_Proveedores_ProveedoresId",
                schema: "kiosco_schema",
                table: "ProductoProveedor");

            migrationBuilder.DropForeignKey(
                name: "FK_Productos_Rubros_RubroId",
                schema: "kiosco_schema",
                table: "Productos");

            migrationBuilder.DropForeignKey(
                name: "FK_RolPermisos_Permisos_PermisoId",
                schema: "kiosco_schema",
                table: "RolPermisos");

            migrationBuilder.DropForeignKey(
                name: "FK_RolPermisos_Roles_RolId",
                schema: "kiosco_schema",
                table: "RolPermisos");

            migrationBuilder.DropForeignKey(
                name: "FK_Stocks_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "Stocks");

            migrationBuilder.DropForeignKey(
                name: "FK_Usuarios_Roles_RolId",
                schema: "kiosco_schema",
                table: "Usuarios");

            migrationBuilder.DropForeignKey(
                name: "FK_Ventas_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "Ventas");

            migrationBuilder.DropTable(
                name: "MovimientosStock",
                schema: "kiosco_schema");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Stocks_CantidadNoNegativa",
                schema: "kiosco_schema",
                table: "Stocks");

            migrationBuilder.DropIndex(
                name: "IX_Proveedores_Cuit",
                schema: "kiosco_schema",
                table: "Proveedores");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PagoProveedores_MontoPositivo",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PagoProveedorAplicaciones_MontoPositivo",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MovimientosCaja_MontoPositivo",
                schema: "kiosco_schema",
                table: "MovimientosCaja");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DetallesVenta_CantidadPositiva",
                schema: "kiosco_schema",
                table: "DetallesVenta");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DetallesIngreso_CantidadPositiva",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DetallesIngreso_CostoUnitarioPositivo",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia");

            migrationBuilder.DropColumn(
                name: "FechaReversion",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropColumn(
                name: "MotivoReversion",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.DropColumn(
                name: "Revertida",
                schema: "kiosco_schema",
                table: "PagoProveedores");

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesIngresoMercaderia_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                column: "IngresoMercaderiaId",
                principalSchema: "kiosco_schema",
                principalTable: "IngresosMercaderia",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesIngresoMercaderia_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesIngresoMercaderia",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesVenta_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "DetallesVenta",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DetallesVenta_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "DetallesVenta",
                column: "VentaId",
                principalSchema: "kiosco_schema",
                principalTable: "Ventas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_IngresosMercaderia_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "IngresosMercaderia",
                column: "ProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Cajas_CajaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "CajaId",
                principalSchema: "kiosco_schema",
                principalTable: "Cajas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MovimientosCaja_Ventas_VentaId",
                schema: "kiosco_schema",
                table: "MovimientosCaja",
                column: "VentaId",
                principalSchema: "kiosco_schema",
                principalTable: "Ventas",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedorAplicaciones_IngresosMercaderia_IngresoMercade~",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "IngresoMercaderiaId",
                principalSchema: "kiosco_schema",
                principalTable: "IngresosMercaderia",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedorAplicaciones_PagoProveedores_PagoProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedorAplicaciones",
                column: "PagoProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "PagoProveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_MovimientosCaja_MovimientoCajaId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "MovimientoCajaId",
                principalSchema: "kiosco_schema",
                principalTable: "MovimientosCaja",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_Proveedores_ProveedorId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "ProveedorId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PagoProveedores_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "PagoProveedores",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductoProveedor_Productos_ProductosId",
                schema: "kiosco_schema",
                table: "ProductoProveedor",
                column: "ProductosId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductoProveedor_Proveedores_ProveedoresId",
                schema: "kiosco_schema",
                table: "ProductoProveedor",
                column: "ProveedoresId",
                principalSchema: "kiosco_schema",
                principalTable: "Proveedores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Productos_Rubros_RubroId",
                schema: "kiosco_schema",
                table: "Productos",
                column: "RubroId",
                principalSchema: "kiosco_schema",
                principalTable: "Rubros",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RolPermisos_Permisos_PermisoId",
                schema: "kiosco_schema",
                table: "RolPermisos",
                column: "PermisoId",
                principalSchema: "kiosco_schema",
                principalTable: "Permisos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RolPermisos_Roles_RolId",
                schema: "kiosco_schema",
                table: "RolPermisos",
                column: "RolId",
                principalSchema: "kiosco_schema",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Stocks_Productos_ProductoId",
                schema: "kiosco_schema",
                table: "Stocks",
                column: "ProductoId",
                principalSchema: "kiosco_schema",
                principalTable: "Productos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Usuarios_Roles_RolId",
                schema: "kiosco_schema",
                table: "Usuarios",
                column: "RolId",
                principalSchema: "kiosco_schema",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Ventas_Usuarios_UsuarioId",
                schema: "kiosco_schema",
                table: "Ventas",
                column: "UsuarioId",
                principalSchema: "kiosco_schema",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
