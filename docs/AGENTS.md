# AGENTS.md — Sistema de Gestión de Kiosco

## Estado del Proyecto

Proyecto en **implementación activa**. Última auditoría de estado: **08/12/2026**
(formalización documental del flujo de cuenta corriente de proveedores; la auditoría
anterior es del 18/11/2026).

**Cierres autorizados por el responsable (Etapas 0, 1, 2 y 4 el 15/11/2026; Etapas 5 a 14 el 18/11/2026; sub-etapas 14.1 a 14.5 el 08/12/2026) — Etapas 0, 1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 y 14 cerradas, y sub-etapas 14.1 a 14.5 cerradas:**

- **Evidencia global de cierre (18/11/2026, Etapas 0–14):** `dotnet build` 0 errores,
  `dotnet test` **295/295 en verde**, `npm run lint` y `npm run build` correctos.
  **Evidencia actual (08/12/2026):** 379/379 tests sin integración en verde.
- **Etapa 0 (Preparación) ✅ cerrada:** ejecutabilidad verificada — la API arranca y sirve
  Swagger (HTTP 200) y `GET /api/Rubros` responde 401 sin token (protección activa).
- **Etapa 1 (Diseño de BD) ✅ cerrada:** migración `20260913230009_InitialCreate`
  **aplicada en `kiosco_db`** verificado contra `__EFMigrationsHistory` de la BD real.
- **Etapa 2 (Arquitectura backend) ✅ cerrada:** incluye el ítem de validaciones: los
  validadores FluentValidation están registrados y **invocados en los controllers
  existentes** (`RubrosController`, `UsuariosController`, `ProductosController` → 400 con
  detalle). Los validadores de todas las entidades con controller están invocados
  (Rubros, Usuarios, Productos, Proveedores, Ingreso de mercadería, Ventas
  y Caja — los de Caja desde la Etapa 10).
- **Etapa 4 (Rubros) ✅ cerrada (15/11/2026):** API CRUD con validadores invocados y permiso
  `rubros.gestionar`, frontend de alta/modificación/baja lógica, 27 tests de la etapa.
- **Etapa 5 (Productos) ✅ cerrada (18/11/2026):** catálogo completo — alta, consulta,
  búsqueda con filtros (RF-016), modificación, baja lógica, precios/costos y asociación con
  rubros; permisos granulares (`productos.consultar/crear/editar/eliminar`), frontend
  `/productos`, **sin imágenes** (fuera de alcance por decisión del responsable del
  18/11/2026), tests de la etapa en verde (**72/72 en total**) y smoke test E2E de login
  real + CRUD verificado contra Firebase/PostgreSQL. **Cierre autorizado por el responsable
  el 18/11/2026.**
- **Etapa 6 (originalmente «Clientes y proveedores») ✅ cerrada (18/11/2026):**
  vigente sólo el CRUD de proveedores (RF-032 a RF-035) con búsqueda por razón
  social/CUIT, validadores Create+Update invocados, permiso sembrado
  `proveedores.gestionar`, consultas solo autenticación, frontend `/proveedores`
  y baja lógica. El módulo Clientes y su permiso `clientes.gestionar` fueron
  **eliminados del alcance por decisión del responsable** (ver sección específica
  más abajo). **Cierre autorizado por el responsable el 18/11/2026.**
- **Etapa 7 (Stock) ✅ cerrada (18/11/2026):** control de existencias (RoadMap §10) —
  consulta general y por producto (RF-021), ingreso (RF-022), egreso (RF-023) con bloqueo
  de stock insuficiente (RF-077), alertas de stock mínimo (RF-026), validador de
  movimientos invocado, permiso `stock.gestionar` (sembrado, cero migraciones), frontend
  `/stock` con vista de alertas y formularios de ingreso/egreso, **25 tests nuevos
  (164/164 en verde)** y smoke test E2E real **17/17 pasos** (0+10=10, 10−4=6, egreso
  insuficiente → 400 con stock intacto, alertas 6>5 sin alerta → 3≤5 con alerta,
  403 sin permiso, contra Firebase/PostgreSQL). RF-024/RF-025 (actualización automática
  por ventas) ya operativa en `VentaService`, verificable en la Etapa 9. **Cierre
  autorizado por el responsable el 18/11/2026.**
- **Etapa 8 (Compras) ✅ cerrada (18/11/2026):** registro de compras a
  proveedores (RF-036) con asociación de proveedor (RF-037), detalles con cantidades y
  costos de adquisición (RF-039) e **incremento automático de stock (RF-038 — test
  central: 0+12=12, acumulativo 12+3=15)**, rollback con stock intacto ante proveedor
  inexistente (404), validador nuevo invocado, permiso existente `stock.gestionar`
  (cero migraciones), frontend `/ingresos` (apartado «Compras») con detalle de compras y link en el Sidebar,
  **23 tests nuevos (187/187 en verde)** y smoke test E2E real **17/17 pasos** (403 sin
  permiso, validaciones 400, contra Firebase/PostgreSQL). El alta devuelve la compra con
  proveedor y productos resueltos (fix aplicado por el propio E2E). **Cierre autorizado
  por el responsable el 18/11/2026.**
- **Etapa 9 (Ventas) ✅ cerrada (18/11/2026):** proceso completo de comercialización
  (RoadMap §12, RF-040 a RF-050) — alta con cálculo de subtotales y total (RF-042/043),
  método de pago (RF-044),
  **usuario vendedor resuelto desde el claim de autenticación (RF-046)**, descuento
  automático de stock (RF-047) con bloqueo de stock insuficiente (RF-025), consulta y
  detalle (RF-048/049), anulación con restitución de stock (RF-050), permisos
  `ventas.consultar/crear/anular`, frontend `/ventas` completo, **36 tests nuevos
  (223/223 en verde)** y smoke test E2E real **22/22 pasos** (vendedor crea venta y no
  puede anular, totales, stock 10−1−2=7, rollback de stock insuficiente, anulación con
  restitución, contra Firebase/PostgreSQL). **Cierre autorizado por el responsable
  el 18/11/2026.**
- **Etapa 10 (Caja) ✅ cerrada (18/11/2026):** control financiero diario (RoadMap §13,
  RF-051 a RF-058) — apertura con monto inicial, movimientos de ingresos/egresos con
  responsable, **asociación de ventas con caja (RF-053)** con ajuste por anulación
  (egreso compensador sin tocar períodos cerrados), resumen con la fórmula
  `inicial + ingresos − egresos`, cierre con diferencia (RF-057), historial,
  permisos `caja.abrir/caja.cerrar/caja.movimientos`, frontend `/caja` completo,
  **43 tests nuevos (266/266 en verde)** y smoke test E2E real **24/24 pasos**
  (fórmula 1000+500−200=1300, venta→caja→anulación neteada, cierre con diferencia
  −50, 403 sin permiso, contra Firebase/PostgreSQL). Fix del E2E: `GET /abierta`
  sin caja devuelve 200 con null (no 204). **Cierre autorizado por el responsable
  el 18/11/2026.**
- **Etapa 11 (Informes y dashboard) ✅ cerrada (18/11/2026):** dashboard e informes
  funcionales (RoadMap §14, RF-059 a RF-072) — resumen del día con las fórmulas
  RF-065 (ganancia) y RF-067 (monto final), indicadores RF-071, cierre diario RF-068,
  ventas del período con filtros fecha/usuario/método (RF-059/060), ganancia
  por período (RF-066), productos más vendidos (RF-063), caja por período (RF-062),
  stock bajo e historial reutilizando módulos existentes (RF-061/RF-069), permisos
  `informes.consultar/exportar`, **exportación Excel de 7 tipos con ClosedXML en
  backend (RNF-057/058, decisión documentada en el csproj y el puerto)**,
  frontend `/informes` completo, **25 tests nuevos (291/291 en verde)** y smoke test
  E2E real **20/20 pasos** (fórmulas 1300/140 verificadas, filtros, 7/7 Excel con
  firma OOXML, 403 de exportación, contra Firebase/PostgreSQL). Bugs corregidos por
  el E2E: fechas `Kind=Utc` exigidas por Npgsql y alineación de reglas de negocio a
  400. **Cierre autorizado por el responsable el 18/11/2026.**
- **Etapa 12 (Integración general) ✅ cerrada (18/11/2026):** comprobación del
  funcionamiento conjunto (RoadMap §15) — el **flujo principal completo de 8 eslabones
  ejecutado de punta a punta en una sola corrida (14/14 pasos OK)**: proveedor →
  compra de mercadería (RF-036/037/039) → actualización de stock 0+10=10 (RF-038) →
  producto disponible (RF-016/021) → venta 300 (RF-040/042/043) → descuento 10−2=8
  (RF-047) → movimiento de caja +300 con saldo 1300 (RF-053) → cierre con diferencia 0
  (RF-056/057) → informe diario consistente (RF-064/065/067: ganancia 130, caja 1300
  en los tres módulos — RF-079). Regresión completa: build 0 errores, 291/291 tests,
  lint y build de frontend correctos. **Sin cambios de código** (etapa de
  comprobación). **Cierre autorizado por el responsable el 18/11/2026.**
- **Etapa 13 (Pruebas de integración completas) ✅ cerrada (18/11/2026):** los **4
  escenarios completos del RoadMap §16 ejecutados contra PostgreSQL de testing real**
  (base dedicada `kiosco_db_test`, recreada por test con la migración de producción —
  SDD §27.3): Escenario 1 Producto (rubro → producto → stock → consulta), Escenario 2
  Mercadería (proveedor → compra con costos → stock 0+5=5), Escenario 3 Venta (caja →
  venta 200 → stock 8 → movimiento RF-053 → saldo 1200) y Escenario 4 Cierre
  (450 ingresos − 100 egresos → saldo 1350 → cierre diferencia 0 → informe diario
  consistente RF-079), con assert explícito del proveedor Npgsql. **4 tests nuevos
  (295/295 en verde).** Sin migraciones nuevas ni cambios en producción; los tests de
  integración requieren PostgreSQL en marcha. **Cierre autorizado por el responsable
  el 18/11/2026.**
- **Etapa 14 (Regresión) ✅ cerrada (18/11/2026):** ejecución de las 4 categorías de
  pruebas del RoadMap §17 — **unitarias 189/189** (RNF-061), **controllers 102/102**
  (RNF-062, en memoria), **integración 4/4** (RNF-063, PostgreSQL de testing) y
  **regresión: batería completa 295/295 + lint 0 + build 0** (SDD §32.4), sin una
  sola falla. **Sin cambios de código** (etapa de ejecución). **Cierre autorizado por
  el responsable el 18/11/2026.**

**Etapa 5 (Productos) — detalle del cierre (cerrada el 18/11/2026):**
API de productos con búsqueda y filtros (nombre, código, rubro, estado, stock — RF-016),
validadores invocados, permisos granulares (`productos.consultar/crear/editar/eliminar`),
frontend `/productos` completo (alta, consulta, filtros, modificación, baja lógica),
21 tests de la etapa (72/72 en total).

**Etapa actual: Etapa 15 — Seguridad y optimización (§18), autorizada e en curso
por el responsable desde el 18/11/2026.** Las sub-etapas 14.1 a 14.5 (cuenta
corriente de proveedores) quedaron formalizadas y cerradas el 08/12/2026; las
etapas 16 y 17 permanecen no iniciadas. No se avanzó a la Etapa 16 sin el cierre
y la autorización de la Etapa 15.

**Decisión del responsable (18/11/2026) — especificación de roles:** el **superusuario**
es el rol **Administrador** (acceso completo a todas las funciones del sistema: control de
roles, control de usuarios y gestión general); el rol **vendedor** es el **Empleado**
(acceso a las opciones básicas del sistema). Documentado en el SDD (RF-006 y RNF-032) y en
el RoadMap (§6 Etapa 3 — Actividades).

**Decisión del responsable (18/11/2026) — eliminación de la función de imágenes:** la
función de guardar imágenes de productos queda **fuera del alcance** del sistema: se
eliminó del `RoadMap.md` (actividades y Firebase Storage de la Etapa 5), del
`SDD_Sistema_Gestion_Kiosco.md` (RF-020, RNF-035 a RNF-038 y demás menciones) y del
código (endpoints, puerto `IStorageService`, adaptador, UI y tests). La columna
`ImagenUrl` permanece inerte en la BD sin migración. Los pasos de imagen del smoke test
E2E (B8–B11) quedan anulados por cambio de alcance, no pendientes.

**Decisión del responsable (09/12/2026) — eliminación completa del módulo Clientes:**
el sistema queda enfocado en pequeños comercios minoristas (kioscos, almacenes y
minimercados), donde las ventas habituales no requieren identificar al comprador.
Se eliminaron la entidad `Cliente`, su CRUD, el selector de clientes en ventas, los
filtros y columnas de clientes en ventas e informes, esa columna en el Excel, el menú
`/clientes`, el permiso `clientes.gestionar` (Id 17) y sus pruebas exclusivas. Las
ventas históricas se preservan íntegramente: la migración
`20261210013356_EliminarModuloClientes` anula la asociación `ClienteId` y elimina la
tabla `Clientes`, y **no fue aplicada a ninguna base de datos**. Los RF-027 a RF-031
y RF-045 quedan documentados como eliminados en el SDD.

**Decisión del responsable — modelo de ACCESO PRIVADO (aprobado y ejecutado en la etapa de
implementación posterior a la Etapa 15):** KioscoProyect **no es un sistema de acceso
público**. Se eliminaron el **registro público** y la **recuperación de contraseña** desde la
pantalla de inicio de sesión, junto con su lógica cliente (`signUp`, `resetPassword`) y el
**autoaprovisionamiento** de usuarios en `GET /api/auth/me`.

- **Evidencia de ejecución:** `dotnet build` 0 errores, `dotnet test` **301/301 en verde**
  (295 previos + 6 nuevos `AuthControllerTests`), `npm run lint` 0, `npm run build` 0
  (14/14 páginas). Archivos tocados: `AuthController.cs`, `login/page.tsx`, `auth.ts`,
  `api.ts`, `AuthProvider.tsx` + `AuthControllerTests.cs` (nuevo).
- **Comportamiento:** UID desconocido → **401** sin escritura; usuario deshabilitado → **403**;
  ambos provocan cierre de sesión en el frontend. El inicio de sesión con usuarios existentes
  y autorizados **no se modificó**.
- **Sin cambios** en base de datos, migraciones, usuarios, roles ni permisos. Sin cambios de
  configuración de Firebase.
- **Pendiente (documentado, no resuelto):** (a) **alta administrativa de usuarios** por el
  superusuario — etapa futura, no implementada; (b) **bloqueo de la creación externa de
  cuentas en Firebase** — fase futura que requiere configuración externa y decisión separada.
- **La documentación fue actualizada en consecuencia** (RoadMap, SDD y Base técnica) bajo
  autorización expresa del responsable.

**Decisión del responsable (08/12/2026) — clave foránea de pagos a proveedores:** la
`FK_PagoProveedores_MovimientosCaja_MovimientoCajaId` de la migración
`20261208194103_PagoHistoricos` queda con **`ON DELETE NO ACTION`**, en lugar del
`ON DELETE CASCADE` que traía desde `20261208004940_PagoProveedores`. La decisión fue
**aceptada expresamente** por el responsable.

- **Objetivo:** proteger el historial financiero — impedir que borrar un movimiento de caja
  elimine silenciosamente el pago asociado.
- **Compatibilidad:** el comportamiento es compatible con el `CHECK`
  `CK_PagoProveedores_OrigenCaja`, que exige un `MovimientoCajaId` no nulo para los pagos de
  origen Sistema y `null` para los de origen Histórico.
- **Alcance:** hoy no existe ninguna operación funcional para borrar movimientos de caja
  (`CajasController` sólo expone GET y POST), por lo que el cambio no altera ningún
  comportamiento en uso.
- **No modificar ni regenerar la migración** `20261208194103_PagoHistoricos` por esta
  decisión. La limitación operativa del rollback queda registrada en
  `docs/DESPLIEGUE_RENDER.md` (§7 Riesgos conocidos).

**Formalización y cierre de las sub-etapas 14.1 a 14.5 (08/12/2026, autorizado
por el responsable):** el flujo de cuenta corriente de proveedores quedó
registrado en `RoadMap.md` (§17.1) y en el SDD (RF-080 a RF-084 y §33.15.1), sin
renumerar las etapas 0–17. La Etapa 15 sigue siendo la etapa actual.

- **Sub-etapas cerradas:** 14.1 filtro de ventas por estado (vigentes/anuladas);
  14.2 resumen de cuentas corrientes de proveedores; 14.3 aplicación automática
  FIFO de pagos; 14.4 pagos históricos y conciliación de deuda inicial;
  14.5 anulación de compras de proveedores.
- **Migraciones:** `20261208194103_PagoHistoricos` (M1) y
  `20261208221713_AnulacionCompras` (M2) **aplicadas y verificadas en
  `kiosco_db`** (`current_database() = kiosco_db`, `localhost:5432`, esquema
  `kiosco_schema`). El historial EF tiene 5 filas. M2 agregó **columnas** a
  `IngresosMercaderia` (`Anulada`, `FechaAnulacion`, `MotivoAnulacion`), **no
  tablas nuevas**; las tablas nuevas del flujo son `PagoProveedores` y
  `PagoProveedorAplicaciones` (migración `20261208004940_PagoProveedores`).
- **Evidencia de verificación ejecutada el 08/12/2026:** `dotnet build
  Backend/Kiosco.sln --no-restore` → 0 errores, 0 advertencias;
  `dotnet test Backend/Kiosco.sln --no-restore --filter
  "FullyQualifiedName!~IntegrationTests"` → **379/379 en verde** (379 pruebas
  aprobadas en la Etapa 5 y confirmadas nuevamente); `npm run lint` → 0;
  `npm run build` → correcto (14/14 páginas). No se ejecutaron pruebas de
  integración ni SQL de escritura.
- **Estructura y conteos verificados en `kiosco_db` (sólo lectura, 08/12/2026):**
  18 tablas base en `kiosco_schema` (incluye `ProductoProveedor`,
  `PagoProveedores` y `PagoProveedorAplicaciones`), 44 índices y 24 claves
  foráneas; Roles 3, Permisos 18, RolPermisos 38, Usuarios 16, Rubros 7,
  Productos 24, Stocks 24, Proveedores 14, Ventas 8,
  DetallesVenta 8, Cajas 7, MovimientosCaja 12, IngresosMercaderia 7,
  DetallesIngresoMercaderia 8, PagoProveedores 0, PagoProveedorAplicaciones 0.
  Clientes 16 era el valor histórico de esa auditoría: el módulo se eliminó el
  09/12/2026 y la migración respectiva **no se aplicó** a la BD.
- **Git preservado:** 35 archivos modificados y 21 sin seguimiento (sin cambios
  de código, migraciones ni configuración; stash vacío).

**Estado del build (18/11/2026):** `dotnet build` (rebuild completo) queda con **1
advertencia preexistente CS0618** (`Program.cs:65`, código de la Etapa 3,
`GoogleCredential.FromJson`) **dejada a propósito** por decisión del responsable: no afecta
el funcionamiento ni es error. Los "0 advertencias" históricos corresponden a builds
incrementales; la advertencia ya existía en el HEAD `c6828b6` (verificado con build de
revisión aislado) — es ajena a la eliminación de imágenes.

**Datos semilla cargados (22/11/2026):** 10 productos (`SEMILLA-001` a `SEMILLA-010`,
ids 15–24, rubro Golosinas) con stock de 8–24 unidades cada uno (vía
`POST /api/Stock/ingreso`) y 10 proveedores (ids 5–14) en
`kiosco_db`, creados **a través de la API real** (login de Administrador, validadores
y permisos incluidos). Son datos de uso normal: se consultan y dan de baja desde la
UI. **Cero cambios de código o esquema**; script de carga fuera del repositorio
(`Temp/opencode/seed_data.mjs`). Los 10 clientes sembrados en su momento (ids 7–16)
son datos históricos de esa auditoría; no se eliminaron ni modificaron.

**Migración a schema propio `kiosco_schema` (22/11/2026, autorizada por el
responsable):** para que esta base pueda compartir instancia de PostgreSQL con otro
proyecto (futuro despliegue en Render) sin conflictos:

- **BD local:** backup previo validado (`pg_dump -Fc` + restauración de prueba real
  16/16 tablas en `Temp/opencode/backups/kiosco_db_backup_20261122.dump`, SHA256
  `1B71C44B…`), luego `CREATE SCHEMA kiosco_schema` + **15 `ALTER TABLE … SET SCHEMA`**
  (cero pérdida de datos: conteos = baseline, 17 FKs y 36 índices intactos verificados).
- **`__EFMigrationsHistory` permanece en `public`** (no se movió; EF la resuelve por
  `search_path` — `HasDefaultSchema` no afecta su ubicación, verificado en el fuente de
  EF Core 9: sale solo de `MigrationsHistoryTable` en las options).
- **Código (5 archivos):** `KioscoDbContext.OnModelCreating` →
  `HasDefaultSchema("kiosco_schema")`; `20260913230009_InitialCreate.cs` →
  `CREATE SCHEMA IF NOT EXISTS` al inicio de `Up()` + `schema:` en 15 `CreateTable`,
  5 `InsertData`, 20 `CreateIndex`, 15 `DropTable` + `principalSchema:` en las 17 FK;
  `InitialCreate.Designer.cs` y `KioscoDbContextModelSnapshot.cs` → `HasDefaultSchema`.
- **Verificaciones EF:** `migrations list` → `InitialCreate` **aplicada, 0 pendientes**;
  `has-pending-model-changes` → **False** (modelo == snapshot); script de BD nueva →
  15 `CREATE TABLE kiosco_schema.*`, 17 `REFERENCES kiosco_schema.*`, 0 tablas en
  `public`; build 0 errores. **No se ejecutó `database update` sobre `kiosco_db` ni se
  tocó `kiosco_db_test`.**

> Los porcentajes de esta sección son **estimaciones de la auditoría del 15/11/2026**,
> recalculadas tras los cierres de las Etapas 0–4. Metodología: se toman las tareas
> documentadas en `RoadMap.md` (actividades + ítems de testing de cada etapa) y se
> clasifican con los estados de la sección "Registro de avance"; ✅ cuentan 1,
> 🟡 cuentan 0,5, 🔵/🔴/⚪ cuentan 0. **No son valores permanentes**: solo reflejan el
> estado en esa fecha y deben recalcarse en la próxima auditoría autorizada.

**Situación por etapa (al 15/11/2026):**

- **Etapa 0 (Preparación): ✅ CERRADA (15/11/2026).**
- **Etapa 1 (Diseño de BD): ✅ CERRADA (15/11/2026).**
- **Etapa 2 (Arquitectura backend): ✅ CERRADA (15/11/2026).**
- **Etapa 3 (Autenticación y autorización): ✅ CERRADA (15/11/2026).** 24 tests.
- **Etapa 4 (Rubros): ✅ CERRADA (15/11/2026).** 27 tests; 51/51 en total.
- **Etapa 5 (Productos): ✅ CERRADA (18/11/2026).** RoadMap §8 — alta, consulta, búsqueda,
  filtros, modificación, baja lógica, precios, costos, asociación con rubros y tests, **sin
  imágenes** (fuera de alcance por decisión del responsable del 18/11/2026). E2E de login
  real + CRUD verificado; 72/72 tests en verde.
- **Etapa 6 (originalmente «Clientes y proveedores»): ✅ CERRADA (18/11/2026).**
  RoadMap §9 — hoy vigente sólo el CRUD de proveedores, búsquedas, baja lógica y
  tests. Clientes fue eliminado del alcance el 09/12/2026.
- **Etapa 7 (Stock): ✅ CERRADA (18/11/2026).** RoadMap §10 — consulta, ingreso, egreso,
  stock mínimo, alertas y actualización automática. E2E real 17/17; 164/164 tests en verde.
- **Etapa 8 (Compras): ✅ CERRADA (18/11/2026).** RoadMap §11 — creación
  de compras, asociación con proveedor, cantidades, costos y actualización de stock.
  E2E real 17/17; 187/187 tests en verde.
- **Etapa 9 (Ventas): ✅ CERRADA (18/11/2026).** RoadMap §12 — creación de ventas,
  cálculos, vendedor, stock automático, consulta, detalle y anulación.
  E2E real 22/22; 223/223 tests en verde.
- **Etapa 10 (Caja): ✅ CERRADA (18/11/2026).** RoadMap §13 — apertura, movimientos,
  ventas en caja, saldo, cierre con diferencias e historial. E2E real 24/24;
  266/266 tests en verde.
- **Etapa 11 (Informes y dashboard): ✅ CERRADA (18/11/2026).** RoadMap §14 —
  dashboard, informes por período, fórmulas de ganancia y caja, exportación Excel
  (7 tipos, ClosedXML). E2E real 20/20; 291/291 tests en verde.
- **Etapa 12 (Integración general): ✅ CERRADA (18/11/2026).** RoadMap §15 — flujo
  principal conjunto verificado 14/14 en una corrida; regresión completa en verde.
- **Etapa 13 (Pruebas de integración completas): ✅ CERRADA (18/11/2026).** RoadMap §16 —
  4 escenarios contra PostgreSQL de testing (kiosco_db_test). 295/295 tests en verde.
- **Etapa 14 (Regresión): ✅ CERRADA (18/11/2026).** RoadMap §17 — 4 categorías
  ejecutadas: 189 unitarias + 102 controllers + 4 integración + batería completa
  295/295, lint 0, build 0.
- **Sub-etapas 14.1 a 14.5 (cuenta corriente de proveedores): ✅ CERRADAS
  (08/12/2026).** RoadMap §17.1 — filtro de ventas por estado, resumen de
  cuentas corrientes, pagos con aplicación FIFO, pagos históricos y anulación
  de compras. RF-080 a RF-084. M1 y M2 aplicadas en `kiosco_db`; 379/379 tests
  (sin integración) en verde.
- **Etapa 15 (Seguridad y optimización) — EN CURSO (18/11/2026, autorizada):**
  RoadMap §18 — revisión de 11 ítems para la entrega; etapa actual tras la
  formalización de las sub-etapas 14.1–14.5 (08/12/2026).
- **Etapas 16 y 17:** no iniciadas.
- **Tests en el proyecto: 379 sin integración en verde (verificado el 08/12/2026;
  379 aprobados al cierre de la Etapa 5).** Los 4 tests de integración no se
  ejecutaron en esta verificación: requieren PostgreSQL y autorización para la
  sandbox preexistente.

**Diagnóstico de siguiente tarea:** las **Etapas 6 a 14** están **cerradas
(18/11/2026)** y las **sub-etapas 14.1 a 14.5** cerradas el **08/12/2026**
(flujo de cuenta corriente de proveedores, formalizado en `RoadMap.md` §17.1 y
en el SDD). Según el orden de `RoadMap.md`, corresponde la **Etapa 15 — Seguridad
y optimización** (§18): revisión de autenticación, autorización, validaciones,
manejo de errores, logs, rendimiento, consultas, variables de entorno, permisos
Firebase, código duplicado y organización — **autorizada por el responsable el
18/11/2026**. Antes de iniciar cualquier tarea deben consultarse los requisitos y
criterios exactos aplicables en `RoadMap.md` y en el SDD. El cierre de la etapa
requerirá autorización expresa del responsable del proyecto.

Avance global estimado al 15/11/2026 (recalculado tras los cierres de Etapas 0–4):
**~37% estricto / ~47% ponderado** (misma metodología descrita arriba, aplicada a las
18 etapas). Estimación de auditoría, no valor permanente.

## Qué es este sistema

Sistema de gestión integral para kioscos (autoservicios):
- **Backend:** C# / .NET 9 / ASP.NET Core Web API
- **Frontend:** Next.js 16 / TypeScript / React 19 / Tailwind CSS 4
- **Base de datos:** PostgreSQL (local, nativo en Windows)
- **Auth:** Firebase Authentication (frontend) + Firebase Admin SDK (backend) —
  **acceso privado**: Firebase autentica la identidad, pero es **PostgreSQL quien decide**
  si ese UID está autorizado para ingresar (ver "Flujo de autenticación")
- **Arquitectura:** Hexagonal (Ports and Adapters)

## Documentos clave

| Archivo | Propósito | Autoridad |
|---------|-----------|-----------|
| `RoadMap.md` | 18 etapas de implementación (Etapa 0-17). | **Autoridad única en el orden de implementación y el alcance por etapa.** |
| `SDD_Sistema_Gestion_Kiosco.md` | **Referencia principal de requisitos.** 78 requerimientos funcionales vigentes (RF-001 a RF-084, con los RF eliminados documentados: RF-020, RF-027 a RF-031 y RF-045), 68 requerimientos no funcionales (sin RNF-035 a RNF-038), arquitectura, estrategia de testing, criterios de finalización (Parte VIII). | **Autoridad en requisitos y criterios de aceptación.** |
| `Base_tecnica.md` | Resumen del stack tecnológico. | Complementario. |

**Consulta obligatoria:** antes de iniciar cualquier tarea se deben leer (o releer) el
`RoadMap.md` (para el orden y el alcance) y los apartados correspondientes del SDD (para los
requisitos y criterios de aceptación de esa etapa). No se trabaja sobre suposiciones.

## Autoridad documental

- El orden de desarrollo lo define **exclusivamente** `docs/RoadMap.md`.
- El alcance funcional de cada etapa lo definen `RoadMap.md` (actividades) y el SDD (RF/RNF).
- Si este archivo AGENTS.md y el roadmap o el SDD dijeran cosas distintas, **vale el
  roadmap/SDD**: este AGENTS.md es solo una guía operativa y debe corregirse (con
  autorización) para realinearse.
- Este archivo no puede crear etapas, reordenarlas ni ampliar su alcance.

## Alcance permitido y cambios que requieren autorización

**Prohibido sin autorización explícita del responsable del proyecto:**
- Implementar funcionalidades que no estén contempladas en la etapa actual según `RoadMap.md` y el SDD.
- Modificar el roadmap, el SDD o la Base técnica.
- Cambiar la arquitectura, el stack o las tecnologías definidas.
- Crear archivos `AGENTS.md` adicionales en otros directorios.
- Refactorizaciones no solicitadas, reorganización de proyectos, eliminación de código o
  cambios "de mejora" que no haya pedido el usuario.
- Avanzar a una etapa posterior antes de cerrar la actual.

**Requiere autorización previa:** cualquier cambio adicional o refactorización que exceda lo
estrictamente pedido en la tarea, aunque parezca mejora evidente. Se propone, se espera
aprobación, se ejecuta.

## Criterios de cierre de etapa

**Diferencia entre etapa implementada y etapa cerrada:** que una etapa tenga su código
escrito **no** significa que esté cerrada. La implementación completada es una condición
necesaria; la validación es la que cierra la etapa.

Una etapa solo se considera **validada y cerrada** cuando **todos** estos puntos se cumplen:

1. Todas las actividades de la etapa están implementadas y son utilizables (no solo
   mencionadas en documentos ni existentes a medias en una capa sin exponer).
2. Los **criterios de aceptación** del SDD aplicables a la etapa están satisfechos.
3. Los **tests** exigidos por la etapa están escritos y **pasan** (`dotnet test` en verde;
   en su caso, suite de frontend correspondiente).
4. No quedan ítems 🔴 ni 🟡 sin justificación explícita y aprobada.
5. La verificación se hace sobre evidencia real (código, ejecución, tests), nunca solo
   porque una tarea figure en un documento.
6. El cierre de la etapa fue **revisado y autorizado** por el responsable del proyecto.

**No se puede avanzar de etapa por iniciativa propia.** El avance lo autoriza el usuario
después de revisar el cierre documentado de la etapa anterior (RNF-065: una funcionalidad no
se considera finalizada con pruebas fallidas relacionadas).

## Registro de avance

El estado del proyecto se registra **únicamente en la sección "Estado del Proyecto" de este
archivo**. Condiciones para actualizarlo:

- **Solo con evidencia verificable** de un cambio real (código inspeccionado, ejecución,
  tests en verde, migración aplicada, etc.), nunca por suposición o por que una tarea figure
  en un documento.
- **Solo con autorización expresa** del responsable del proyecto. No se modifica el estado
  automáticamente.
- Se conserva la fecha de la última auditoría y se indica qué evidencia respalda el cambio.

Estados a usar, con evidencia:

| Estado | Significado |
|--------|-------------|
| ✅ COMPLETADA | Implementada, verificada con evidencia y con sus tests en verde. |
| 🟡 PARCIAL | Implementada pero con aspectos pendientes (detallar cuáles). |
| 🔵 EN VERIFICACIÓN | Aparentemente implementada, falta evidencia para confirmarla. |
| 🔴 PENDIENTE | No implementada dentro de una etapa en curso. |
| ⚪ NO INICIADA | Corresponde a una etapa futura. |

Regla: **no marcar ✅ sin evidencia verificable** (código + ejecución/tests). Las desviaciones
detectadas (trabajo fuera de orden, alcance adelantado) se anotan en el estado de la etapa
correspondiente, sin borrarlas ni justificarlas.

## Contradicciones entre documentación y código

Ante una diferencia entre documentos y código:

1. **No elegir una versión por iniciativa propia.** No modificar el roadmap, el SDD ni el
   código para "resolverla" sin autorización.
2. Registrar la contradicción en la sección "Estado del Proyecto" (o señalarla al usuario
   en la respuesta) indicando: qué dice el documento, qué hace el código y qué etapa queda
   afectada.
3. Esperar la decisión del usuario: corregir el documento, corregir el código, o aceptar la
   diferencia como temporal.
4. Mientras tanto, en dudas de alcance u orden, **prevalece `RoadMap.md`**.

## Reglas de arquitectura (del SDD)

- Arquitectura hexagonal: Domain → Application → Infrastructure → API
- Domain NO debe depender de: PostgreSQL, EF Core, Firebase, Serilog, ASP.NET Core
- Las dependencias apuntan hacia el núcleo
- Los Controllers no contienen lógica de negocio
- Usar DTOs para todo transporte de datos de la API (nunca exponer entidades EF directamente)
- Usar FluentValidation para validación de entrada (separado de controllers)
- IDs son `int` autoincremental (PostgreSQL Identity Columns), nunca Guid/UUID
- Todas las eliminaciones son lógicas (soft delete), nunca físicas

## Estructura de entidades

```
Usuario, Rol, Permiso, RolPermiso, Rubro, Producto, Proveedor,
Stock, Venta, DetalleVenta, Caja, MovimientoCaja,
IngresoMercaderia, DetalleIngresoMercaderia,
PagoProveedor, PagoProveedorAplicacion
```

## Estructura del proyecto

```
Backend/
├── Kiosco.Domain/          # Entidades, ValueObjects, Enums, Excepciones, Interfaces
├── Kiosco.Application/     # DTOs, Interfaces, Servicios, UseCases, Validators, Mappings
├── Kiosco.Infrastructure/  # Persistencia (EF Core), Firebase, Logging (Serilog)
├── Kiosco.API/             # Controllers, Middleware, Extensions, Program.cs
└── Kiosco.Tests/           # UnitTests, ControllerTests, IntegrationTests (aún sin crear)

frontend/
├── src/
│   ├── app/                # Next.js App Router
│   ├── components/         # Componentes React reutilizables
│   ├── lib/                # Firebase config, auth helpers
│   ├── services/           # Cliente API REST
│   ├── types/              # Interfaces TypeScript
│   └── hooks/              # Custom hooks
```

## Flujo de autenticación (acceso privado)

```
Next.js → Firebase Auth SDK → Firebase ID Token
    → Authorization: Bearer <token>
    → ASP.NET Core → Firebase Admin SDK valida token (identidad)
    → Firebase UID → ¿existe como Usuario activo en PostgreSQL?
        → SÍ  → Roles → Permisos → acceso según el rol
        → NO  → HTTP 401, sin crear registros ni asignar roles
```

**Reglas del modelo de acceso privado:**

- **Firebase Authentication solo autentica** (verifica quién es). **No otorga acceso por sí
  sola**: quien autoriza el ingreso es **PostgreSQL**, a través del usuario interno asociado
  al UID.
- **Sin autoaprovisionamiento.** `GET /api/auth/me` **no crea usuarios**: si el UID
  autenticado no existe como usuario previamente autorizado, responde **401** *("Usuario no
  autorizado. Contacte al administrador."*) y **no escribe en la base de datos ni asigna
  roles**. Un UID deshabilitado responde **403**.
- **Cierre de sesión en el frontend** ante 401 o 403 de `/api/auth/me` (el usuario rechazado
  no conserva la sesión). Los fallos de red transitorios y los errores 500 **no** cierran
  sesión.
- **No existe registro público.** La pantalla `/login` **no ofrece** opción de registrarse ni
  de recuperar/restablecer la contraseña: son funcionalidades **eliminadas del alcance**.
- **Alta administrativa pendiente:** el alta de usuarios corresponderá al **superusuario
  (rol Administrador)** en una etapa futura de gestión administrativa de usuarios, que
  **todavía no está implementada**. No confundir con el registro público eliminado.
- **Bloqueo de creación externa de cuentas en Firebase:** pendiente como **fase futura**
  separada; requiere **configuración externa** fuera de este repositorio (ver "Fase 6" del
  plan de implementación). Mientras no se implemente, una cuenta creada externamente en
  Firebase **no puede ingresar** (el backend la rechaza), pero el alta en sí no está
  bloqueada.

## Orden de implementación

Seguir estrictamente las etapas 0-17 del `RoadMap.md`. Cada etapa debe pasar tests antes de
avanzar. **No se salta, ni se repite, ni se inventa una etapa por iniciativa propia.**
Cadena de dependencias clave:

```
Preparación → DB Design → Arquitectura Backend → Auth → Rubros → Productos
→ Proveedores → Stock → Compras → Ventas → Caja
→ Informes → Integración → Testing Completo → Seguridad → Docs → Entrega
```

## Estrategia de testing

- **Tests unitarios:** Reglas de dominio, use cases, servicios, validadores, cálculos
- **Tests de controllers:** Proveedor de DB en memoria
- **Tests de integración:** Base de datos PostgreSQL dedicada de testing
- **Regresión:** Suite completa de tests después de cada cambio significativo
- Framework: xUnit, FluentAssertions (recomendado)
- **Estado actual (08/12/2026): 379 tests sin integración en verde**, más 4 tests de
  integración que requieren PostgreSQL de testing y autorización para la sandbox
  preexistente. La batería de la Etapa 3 ya quedó incorporada a esa cifra; no es
  una tarea pendiente (ver "Estado del Proyecto").

## Comandos

```bash
# Backend
dotnet restore
dotnet build
dotnet test
dotnet run --project Backend/Kiosco.API

# Frontend
cd frontend
npm install
npm run dev
npm run build
npm run lint
```

## Convenciones

- Naming en español para entidades de dominio (Producto, Venta, Caja, etc.)
- Naming en inglés para código técnico (services, controllers, etc.)
- Usar `appsettings.json` + User Secrets + variables de entorno para configuración (nunca hardcodear secretos)
- Serilog para logging, nunca registrar passwords/tokens/credenciales
- Swagger/OpenAPI para documentación de la API
- ClosedXML o EPPlus para exportaciones Excel (seleccionar durante implementación)

## Firebase MCP

Cuando una tarea involucre Firebase, utiliza preferentemente el MCP oficial de Firebase para
inspeccionar o gestionar recursos en lugar de asumir configuraciones.

El MCP no modifica el alcance de las fases del roadmap: disponer de una herramienta Firebase
no autoriza a implementar servicios Firebase antes de la fase correspondiente.

Nunca inventes valores de configuración Firebase ni almacenes credenciales o secretos en el
repositorio.
