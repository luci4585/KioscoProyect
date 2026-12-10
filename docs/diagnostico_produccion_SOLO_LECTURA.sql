-- =============================================================================
-- DIAGNÓSTICO PREVIO AL DESPLIEGUE DE KIOSCOPROYECT — SOLO LECTURA
-- =============================================================================
-- Propósito: comprobar en la base de PRODUCCIÓN (PostgreSQL en Render) que los
-- datos cumplen las restricciones que agregan las migraciones pendientes:
--   20261210013356_EliminarModuloClientes
--   20261210104407_ProteccionesIntegridad
--   20261210150608_IntegridadHistorialReversion
--
-- GARANTÍAS:
--   * Todo el script corre dentro de una transacción READ ONLY que termina en
--     ROLLBACK. Ninguna sentencia puede modificar datos ni esquema.
--   * No contiene INSERT, UPDATE, DELETE, ALTER, CREATE ni DROP.
--   * Ejecutar solo con un usuario de lectura o con el usuario owner en modo
--     lectura. Anotar la salida de cada bloque en el registro de despliegue.
--
-- CÓMO INTERPRETAR: cada bloque indica el resultado esperado. Cualquier fila o
-- valor distinto del esperado es un BLOQUEANTE: NO desplegar hasta resolverlo
-- con una decisión explícita del responsable (no modificar datos para cumplir).
-- =============================================================================

BEGIN;
SET TRANSACTION READ ONLY;

-- -----------------------------------------------------------------------------
-- 0. Identidad de la base y versión del servidor.
--    Esperado: current_database() = la base de producción de Render.
--    Versión: registrar; el dump local se generó con PostgreSQL 18.
-- -----------------------------------------------------------------------------
SELECT current_database() AS base, current_user AS usuario, version() AS version_servidor;

-- -----------------------------------------------------------------------------
-- 1. Historial de migraciones aplicadas.
--    Esperado: 5 filas, la última 20261208221713_AnulacionCompras.
--    Si aparecen las 3 pendientes, ya fueron aplicadas: NO volver a aplicarlas.
-- -----------------------------------------------------------------------------
SELECT "MigrationId", "ProductVersion"
FROM public."__EFMigrationsHistory"
ORDER BY "MigrationId";

-- -----------------------------------------------------------------------------
-- 2. Cajas abiertas (índice único UX_Cajas_UnaAbierta).
--    Esperado: 0 o 1 fila.
-- -----------------------------------------------------------------------------
SELECT "Id", "Abierta"
FROM kiosco_schema."Cajas"
WHERE "Abierta" = true;

-- -----------------------------------------------------------------------------
-- 3. CUIT de proveedores duplicados (IX_Proveedores_Cuit es ÚNICO sobre TODAS
--    las filas, incluidas las dadas de baja: no filtrar por "Activo").
--    Esperado: 0 filas.
-- -----------------------------------------------------------------------------
SELECT "Cuit", COUNT(*) AS filas
FROM kiosco_schema."Proveedores"
WHERE "Cuit" IS NOT NULL
GROUP BY "Cuit"
HAVING COUNT(*) > 1;

-- 3b. CUIT vacíos (un '' se considera valor y colisiona entre sí).
--     Esperado: 0.
SELECT COUNT(*) AS cuit_vacios
FROM kiosco_schema."Proveedores"
WHERE "Cuit" = '';

-- -----------------------------------------------------------------------------
-- 4. Stock negativo (CK_Stocks_CantidadNoNegativa).
--    Esperado: 0 filas.
-- -----------------------------------------------------------------------------
SELECT "ProductoId", "Cantidad"
FROM kiosco_schema."Stocks"
WHERE "Cantidad" < 0;

-- -----------------------------------------------------------------------------
-- 5. Cantidades, costos y montos no positivos (checks CK_*_Positiv*).
--    Esperado: 0 en todas las filas.
-- -----------------------------------------------------------------------------
SELECT 'PagoProveedores.Monto'                       AS control, COUNT(*) AS incumplen
  FROM kiosco_schema."PagoProveedores"             WHERE "Monto" <= 0
UNION ALL
SELECT 'PagoProveedorAplicaciones.Monto',            COUNT(*)
  FROM kiosco_schema."PagoProveedorAplicaciones"   WHERE "Monto" <= 0
UNION ALL
SELECT 'MovimientosCaja.Monto',                      COUNT(*)
  FROM kiosco_schema."MovimientosCaja"             WHERE "Monto" <= 0
UNION ALL
SELECT 'DetallesVenta.Cantidad',                     COUNT(*)
  FROM kiosco_schema."DetallesVenta"               WHERE "Cantidad" <= 0
UNION ALL
SELECT 'DetallesIngresoMercaderia.Cantidad',         COUNT(*)
  FROM kiosco_schema."DetallesIngresoMercaderia"   WHERE "Cantidad" <= 0
UNION ALL
SELECT 'DetallesIngresoMercaderia.CostoUnitario',    COUNT(*)
  FROM kiosco_schema."DetallesIngresoMercaderia"   WHERE "CostoUnitario" <= 0;

-- -----------------------------------------------------------------------------
-- 6. Reconciliación previa del backfill de MovimientosStock.
--    La apertura calculada es: Stocks.Cantidad - compras vigentes + ventas vigentes.
--    Si es NEGATIVA, la guarda final de la migración ABORTARÁ la transacción
--    (no se modifica nada, pero el despliegue queda bloqueado).
--    Esperado: 0 filas.
-- -----------------------------------------------------------------------------
WITH compras AS (
    SELECT d."ProductoId" AS pid, SUM(d."Cantidad") AS q
    FROM kiosco_schema."DetallesIngresoMercaderia" d
    JOIN kiosco_schema."IngresosMercaderia" i ON i."Id" = d."IngresoMercaderiaId"
    WHERE i."Anulada" = false
    GROUP BY 1
),
ventas AS (
    SELECT d."ProductoId" AS pid, SUM(d."Cantidad") AS q
    FROM kiosco_schema."DetallesVenta" d
    JOIN kiosco_schema."Ventas" v ON v."Id" = d."VentaId"
    WHERE v."Anulada" = false
    GROUP BY 1
)
SELECT s."ProductoId",
       s."Cantidad"                                             AS stock_actual,
       COALESCE(c.q, 0)                                         AS compras_vigentes,
       COALESCE(v.q, 0)                                         AS ventas_vigentes,
       s."Cantidad" - COALESCE(c.q, 0) + COALESCE(v.q, 0)       AS apertura_calculada
FROM kiosco_schema."Stocks" s
LEFT JOIN compras c ON c.pid = s."ProductoId"
LEFT JOIN ventas  v ON v.pid = s."ProductoId"
WHERE s."Cantidad" - COALESCE(c.q, 0) + COALESCE(v.q, 0) < 0;

-- 6b. Productos con compras o ventas y SIN fila en Stocks (la guarda también
--     los rechaza). Esperado: 0 filas.
WITH operaciones AS (
    SELECT d."ProductoId" AS pid
    FROM kiosco_schema."DetallesIngresoMercaderia" d
    UNION
    SELECT d."ProductoId" AS pid
    FROM kiosco_schema."DetallesVenta" d
)
SELECT o.pid
FROM operaciones o
WHERE NOT EXISTS (SELECT 1 FROM kiosco_schema."Stocks" s WHERE s."ProductoId" = o.pid);

-- 6c. Tablas/columnas que las migraciones CREAN o AGREGAN: deben NO existir aún.
--     Esperado: to_regclass = NULL y 0 filas de columnas.
SELECT to_regclass('kiosco_schema."MovimientosStock"') AS movimientos_stock_ya_existe;
SELECT table_name, column_name
FROM information_schema.columns
WHERE table_schema = 'kiosco_schema'
  AND ((table_name = 'PagoProveedores' AND column_name IN ('Revertida','FechaReversion','MotivoReversion','IdempotenciaClave'))
    OR (table_name = 'PagoProveedorAplicaciones' AND column_name = 'IdempotenciaClave'));

-- 6d. Columna que usa el backfill para la fecha de anulación de compras.
--     Esperado: 1 fila (existe desde 20261208221713_AnulacionCompras).
SELECT column_name
FROM information_schema.columns
WHERE table_schema = 'kiosco_schema' AND table_name = 'IngresosMercaderia'
  AND column_name IN ('Anulada', 'FechaAnulacion');

-- -----------------------------------------------------------------------------
-- 7. Clientes retirados: se CONSERVAN. Informativo, sin acción.
-- -----------------------------------------------------------------------------
SELECT COUNT(*) AS ventas_con_cliente_historico
FROM kiosco_schema."Ventas"
WHERE "ClienteId" IS NOT NULL;

SELECT COUNT(*) AS clientes_historicos
FROM kiosco_schema."Clientes";

-- 8. Permiso 17 (debe quedar desactivado tras la migración; hoy informativo).
SELECT "Id", "Codigo", "Activo"
FROM kiosco_schema."Permisos"
WHERE "Id" = 17;

-- -----------------------------------------------------------------------------
-- 9. Conteos de referencia para comparar antes y después del despliegue.
--    No se espera ningún cambio en estas tablas por la migración de Clientes.
-- -----------------------------------------------------------------------------
SELECT 'Ventas' AS tabla, COUNT(*) AS filas FROM kiosco_schema."Ventas"
UNION ALL SELECT 'DetallesVenta', COUNT(*) FROM kiosco_schema."DetallesVenta"
UNION ALL SELECT 'IngresosMercaderia', COUNT(*) FROM kiosco_schema."IngresosMercaderia"
UNION ALL SELECT 'DetallesIngresoMercaderia', COUNT(*) FROM kiosco_schema."DetallesIngresoMercaderia"
UNION ALL SELECT 'Cajas', COUNT(*) FROM kiosco_schema."Cajas"
UNION ALL SELECT 'MovimientosCaja', COUNT(*) FROM kiosco_schema."MovimientosCaja"
UNION ALL SELECT 'PagoProveedores', COUNT(*) FROM kiosco_schema."PagoProveedores"
UNION ALL SELECT 'PagoProveedorAplicaciones', COUNT(*) FROM kiosco_schema."PagoProveedorAplicaciones"
UNION ALL SELECT 'Stocks', COUNT(*) FROM kiosco_schema."Stocks"
UNION ALL SELECT 'Proveedores', COUNT(*) FROM kiosco_schema."Proveedores";

ROLLBACK;
