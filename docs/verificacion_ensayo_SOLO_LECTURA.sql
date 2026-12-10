-- =============================================================================
-- VERIFICACIÓN DEL ENSAYO — SOLO LECTURA — para kiosco_scratch_ensayo
-- =============================================================================
-- Ejecutar DOS veces sobre la base de ensayo, con el mismo archivo:
--   A) ANTES de migrar (tras restaurar el respaldo)  -> línea base
--   B) DESPUÉS de migrar                            -> comparar con A
-- Guarda la salida de cada corrida y compara los conteos de la sección 3.
-- Solo contiene SELECT dentro de una transacción READ ONLY que termina en ROLLBACK.
-- Si la base no es la de ensayo, el script se detiene antes de leer nada.
-- =============================================================================

\set ON_ERROR_STOP on

-- 0. Guarda de identidad: detener si la base es una prohibida.
SELECT current_database() AS base_conectada;
DO $$
BEGIN
    IF current_database() <> 'kiosco_scratch_ensayo' THEN
        RAISE EXCEPTION 'Esta verificación solo corre en kiosco_scratch_ensayo (actual: %)', current_database();
    END IF;
END $$;

BEGIN;
SET TRANSACTION READ ONLY;

-- 1. Versión del servidor (informativo).
SELECT version() AS version_servidor;

-- 2. Historial de migraciones.
--    Antes (A): 5 filas, última 20261208221713_AnulacionCompras.
--    Después (B): 8 filas, última 20261210150608_IntegridadHistorialReversion.
SELECT "MigrationId", "ProductVersion"
FROM public."__EFMigrationsHistory"
ORDER BY "MigrationId";

-- 3. Conteos históricos. Deben ser IGUALES en A y B.
SELECT 'Ventas' AS tabla, COUNT(*) AS filas FROM kiosco_schema."Ventas"
UNION ALL SELECT 'DetallesVenta', COUNT(*) FROM kiosco_schema."DetallesVenta"
UNION ALL SELECT 'IngresosMercaderia', COUNT(*) FROM kiosco_schema."IngresosMercaderia"
UNION ALL SELECT 'DetallesIngresoMercaderia', COUNT(*) FROM kiosco_schema."DetallesIngresoMercaderia"
UNION ALL SELECT 'Cajas', COUNT(*) FROM kiosco_schema."Cajas"
UNION ALL SELECT 'MovimientosCaja', COUNT(*) FROM kiosco_schema."MovimientosCaja"
UNION ALL SELECT 'Stocks', COUNT(*) FROM kiosco_schema."Stocks"
UNION ALL SELECT 'Proveedores', COUNT(*) FROM kiosco_schema."Proveedores"
UNION ALL SELECT 'Clientes (conservada, sin mapear)', COUNT(*) FROM kiosco_schema."Clientes"
UNION ALL SELECT 'Ventas con ClienteId', COUNT(*) FROM kiosco_schema."Ventas" WHERE "ClienteId" IS NOT NULL;

-- 3b. Sumas de control de importes (deben coincidir en A y B).
SELECT 'PagoProveedores.Monto' AS control, COALESCE(SUM("Monto"), 0) AS valor FROM kiosco_schema."PagoProveedores"
UNION ALL SELECT 'MovimientosCaja.Monto', COALESCE(SUM("Monto"), 0) FROM kiosco_schema."MovimientosCaja"
UNION ALL SELECT 'Stocks.Cantidad', COALESCE(SUM("Cantidad"), 0) FROM kiosco_schema."Stocks";

-- 4. Existencia de objetos nuevos (B debe mostrar todos; A debe mostrar ninguno).
SELECT to_regclass('kiosco_schema."MovimientosStock"') AS movimientos_stock;

SELECT indexname
FROM pg_indexes
WHERE schemaname = 'kiosco_schema'
  AND indexname IN (
      'UX_PagoProveedores_IdempotenciaClave',
      'UX_PagoProveedorAplicaciones_IdempotenciaClave',
      'UX_Cajas_UnaAbierta',
      'IX_Proveedores_Cuit',
      'IX_MovimientosStock_Origen_OrigenId',
      'IX_MovimientosStock_ProductoId_Fecha',
      'IX_MovimientosStock_UsuarioId')
ORDER BY indexname;

SELECT conname
FROM pg_constraint
WHERE connamespace = 'kiosco_schema'::regnamespace
  AND conname IN (
      'CK_Stocks_CantidadNoNegativa',
      'CK_PagoProveedores_MontoPositivo',
      'CK_PagoProveedorAplicaciones_MontoPositivo',
      'CK_MovimientosCaja_MontoPositivo',
      'CK_DetallesVenta_CantidadPositiva',
      'CK_DetallesIngreso_CantidadPositiva',
      'CK_DetallesIngreso_CostoUnitarioPositivo')
ORDER BY conname;

-- Columnas nuevas (B: 4 + 1 filas esperadas; A: 0).
SELECT table_name, column_name
FROM information_schema.columns
WHERE table_schema = 'kiosco_schema'
  AND ((table_name = 'PagoProveedores' AND column_name IN ('Revertida','FechaReversion','MotivoReversion','IdempotenciaClave'))
    OR (table_name = 'PagoProveedorAplicaciones' AND column_name = 'IdempotenciaClave'))
ORDER BY table_name, column_name;

-- 5. Integridad de datos. Esperado en B: todos los conteos en 0.
SELECT 'Stock negativo' AS control, COUNT(*) AS incumplen FROM kiosco_schema."Stocks" WHERE "Cantidad" < 0
UNION ALL
SELECT 'CUIT duplicados', COUNT(*) FROM (
    SELECT "Cuit" FROM kiosco_schema."Proveedores" WHERE "Cuit" IS NOT NULL GROUP BY "Cuit" HAVING COUNT(*) > 1) d
UNION ALL
SELECT 'CUIT vacíos', COUNT(*) FROM kiosco_schema."Proveedores" WHERE "Cuit" = ''
UNION ALL
SELECT 'Cajas abiertas > 1', CASE WHEN COUNT(*) > 1 THEN COUNT(*) ELSE 0 END FROM kiosco_schema."Cajas" WHERE "Abierta" = true
UNION ALL
SELECT 'PagoProveedores.Monto <= 0', COUNT(*) FROM kiosco_schema."PagoProveedores" WHERE "Monto" <= 0
UNION ALL
SELECT 'DetallesVenta.Cantidad <= 0', COUNT(*) FROM kiosco_schema."DetallesVenta" WHERE "Cantidad" <= 0
UNION ALL
SELECT 'DetallesIngreso.Cantidad <= 0', COUNT(*) FROM kiosco_schema."DetallesIngresoMercaderia" WHERE "Cantidad" <= 0
UNION ALL
SELECT 'DetallesIngreso.CostoUnitario <= 0', COUNT(*) FROM kiosco_schema."DetallesIngresoMercaderia" WHERE "CostoUnitario" <= 0;

-- Las secciones 6 y 6b solo corren si existe MovimientosStock (en A no existe).
SELECT to_regclass('kiosco_schema."MovimientosStock"') IS NOT NULL AS existe_ledger \gset
\if :existe_ledger
-- 6. Consistencia de MovimientosStock con Stocks (solo en B).
--    Esperado: 0 filas. Si hay filas, la guarda de la migración habría abortado.
SELECT s."ProductoId", s."Cantidad" AS stock_actual, COALESCE(m.saldo, 0) AS saldo_ledger
FROM kiosco_schema."Stocks" s
LEFT JOIN (
    SELECT "ProductoId" AS pid,
           SUM(CASE WHEN "TipoMovimiento" = 'Ingreso' THEN "Cantidad" ELSE -"Cantidad" END) AS saldo
    FROM kiosco_schema."MovimientosStock" GROUP BY 1
) m ON m.pid = s."ProductoId"
WHERE COALESCE(m.saldo, 0) <> s."Cantidad";

-- 6b. Movimientos por origen (informativo; en B debe existir "Apertura" si hubo stock inicial).
SELECT "Origen", "TipoMovimiento", COUNT(*) AS filas, SUM("Cantidad") AS cantidad
FROM kiosco_schema."MovimientosStock"
GROUP BY "Origen", "TipoMovimiento"
ORDER BY "Origen", "TipoMovimiento";
\endif

-- 7. Permiso 17 (esperado tras migrar: Activo = false).
SELECT "Id", "Codigo", "Activo" FROM kiosco_schema."Permisos" WHERE "Id" = 17;

ROLLBACK;
