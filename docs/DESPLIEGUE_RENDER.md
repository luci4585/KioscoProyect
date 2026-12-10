# Despliegue en Render — Sistema de Gestión de Kiosco

> **Alcance de este documento:** procedimiento de despliegue a Render (API ASP.NET Core +
> frontend Next.js + base de datos PostgreSQL compartida), variables de entorno,
> restauración del backup y verificaciones. **No contiene credenciales.**
>
> Estado de referencia: esquema propio `kiosco_schema` implementado y verificado
> (ver `docs/AGENTS.md`, registro "Migración a schema propio kiosco_schema").

---

## 1. Arquitectura final de bases de datos y esquemas

```
Base de datos (una sola instancia PostgreSQL compartida con otros proyectos)
├── public                          ← SOLO objetos técnicos de EF Core
│   └── __EFMigrationsHistory       (5 filas: InitialCreate,
│                                   ProductoProveedorPrecioCompra,
│                                   PagoProveedores, PagoHistoricos,
│                                   AnulacionCompras)
└── kiosco_schema                   ← TODO el dominio de este proyecto
                                       (18 tablas al 08/12; 17 tras eliminar Clientes)
    ├── Usuarios, Roles, Permisos, RolPermisos
    ├── Rubros, Productos, ProductoProveedor, Stocks
    ├── Proveedores
    ├── Ventas, DetallesVenta
    ├── Cajas, MovimientosCaja
    ├── IngresosMercaderia, DetallesIngresoMercaderia
    └── PagoProveedores, PagoProveedorAplicaciones
    + 44 índices · 24 claves foráneas (verificación de lectura, 08/12/2026)
```

**Mecanismos que lo sostienen (verificados):**

| Capa | Mecanismo | Efecto |
|---|---|---|
| SQL de la aplicación | `HasDefaultSchema("kiosco_schema")` en `KioscoDbContext.OnModelCreating` | **Toda** la consulta sale calificada: `kiosco_schema."Tabla"` → cero dependencia de `search_path` |
| Historial de migraciones EF | `__EFMigrationsHistory` **no** se movió a `kiosco_schema`; `HasDefaultSchema` **no** afecta su ubicación (sale solo de `MigrationsHistoryTable` en las options, no configurado) → se resuelve por `search_path` (`"$user", public`) | La tabla permanece en **`public`** local y en Render |
| Migración `InitialCreate` | Editada: `CREATE SCHEMA IF NOT EXISTS` al inicio de `Up()` + `schema:`/`principalSchema:` en todas las operaciones | Una base **vacía nueva** crea todo en `kiosco_schema` con un solo `database update` (o con el restore del backup) |
| Aislamiento multi-proyecto | Otro proyecto puede usar `public` o su propio schema | Sin conflictos posibles: el SQL de este proyecto nunca es genérico |

**Por qué esto es portable a Render:** no hay nada ligado al entorno local — ni
`search_path` especial, ni roles, ni extensiones. Cualquier PostgreSQL 14+ con el usuario
owner de la base funciona igual.

---

## 2. Variables de entorno y cadenas de conexión (producción)

### 2.1 Backend (servicio Web de Render)

| Variable | Ejemplo de valor | Notas |
|---|---|---|
| `ConnectionStrings__DefaultConnection` | `Host=<host>.render.com;Port=5432;Database=<bd>;Username=<usuario>;Password=<clave>;SSL Mode=Require` | Formato **Npgsql** (clave=valor), **NO** el formato `postgres://` que entrega Render. `SSL Mode=Require` es **obligatorio** (Npgsql no lo trae por defecto y Render exige TLS) |
| `Firebase__ServiceAccountJsonBase64` | base64 del JSON de service account | **Si falta, la app truena al arrancar** (`Program.cs` lanza excepción explícita). Se genera con: `[Convert]::ToBase64String([IO.File]::ReadAllBytes('serviceAccount.json'))` |
| `ASPNETCORE_ENVIRONMENT` | `Production` | Valor por defecto de Render |
| `PORT` | `10000` (lo asigna Render) | Debe consumirse en el start command (ver §3.2) |

**Mecanismo real del servicio existente `KioscoProyect` (verificado en el dashboard de Render, 10/12/2026):**
runtime nativo (la etiqueta del dashboard dice "Python 3", pero el build instala .NET), **Root Directory `Backend/`**, sin Docker, Auto-Deploy `On Commit` sobre `master`, Pre-Deploy vacío.

**Build Command (tal como lo ejecuta el último despliegue exitoso, `8ade793`):**
```bash
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 9.0 --install-dir "$PWD/.dotnet" && "$PWD/.dotnet/dotnet" publish Kiosco.API/Kiosco.API.csproj -c Release -o out
```

**Start Command (tal como lo ejecuta Render):**
```bash
"$PWD/.dotnet/dotnet" out/Kiosco.API.dll --urls http://0.0.0.0:${PORT:-10000}
```
> `dotnet` **no** está en el PATH de Render: el binario es `"$PWD/.dotnet/dotnet"`, instalado por el
> script del build. Una versión con `dotnet out/Kiosco.API.dll` (sin ruta) fallaría al arrancar.
> El build descarga el SDK 9 en cada despliegue (dependencia externa de dot.net). Sin cambios de
> hosting: el servicio se conserva tal cual.
> **Verificado localmente (23/11/2026):** con esta variante + env vars
> (`ASPNETCORE_ENVIRONMENT=Production`, `Firebase__ServiceAccountJsonBase64`, `PORT`),
> la API arranca en **`Hosting environment: Production`** escuchando en **`0.0.0.0:$PORT`**.
> **`--no-launch-profile` es necesario**: sin él, `dotnet run` usa
> `Properties/launchSettings.json` y **sobrescribe** `ASPNETCORE_ENVIRONMENT` a
> `Development` (probado: quedaba en Development aunque la env var dijera Production).
> `$PORT` **sí se expande** en el start command (Render lo ejecuta vía shell).
> Sin `--urls`, Kestrel escucha en `localhost:5000` y **no acepta conexiones externas**.
> Sin la env var del service account en Producción, la app **truena al arrancar**
> (probado: `Firebase:ServiceAccountJsonBase64 no está configurado`).

> ⚠️ **Método de despliegue: Render nativo, SIN Docker.** El uso de Docker quedó
> **descartado por decisión del responsable (23/11/2026)**; no hay `Dockerfile` ni
> `.dockerignore` en el repositorio. **Compatibilidad y comandos de build/start con
> Runtime nativo de .NET 9 en Render: POR VERIFICAR** antes de aprovisionar (ver §9).
> Lo verificado localmente hasta la fecha (no implica compatibilidad con Render):
> `dotnet publish -c Release` exit 0; la DLL publicada arranca con
> `--urls http://0.0.0.0:$PORT` escuchando en `0.0.0.0` (Kestrel, Producción).

**Opcional:** `Serilog__MinimumLevel__Default=Information`. El sink a archivo
(`logs/log-*.txt`) escribe en disco efímero de Render — irrelevante, se pierde en cada
redeploy; la salida a consola es la que Render captura.

### 2.2 Frontend (proyecto Vercel — el frontend NO se despliega en Render)

> **Arquitectura real:** backend ASP.NET Core en Render · frontend Next.js en **Vercel** ·
> PostgreSQL en Render. Las variables de esta sección se configuran en Vercel
> (Project → Settings → Environment Variables), no en Render.

| Variable | Notas |
|---|---|
| `NEXT_PUBLIC_API_URL` | URL pública de la API, ej. `https://<api>.onrender.com` (sin `/api`). ⚠️ Si falta, el código cae al fallback `http://localhost:5009` → roto en producción (`src/services/api.ts`) |
| `NEXT_PUBLIC_FIREBASE_API_KEY` | mismas 6 de Firebase que en `.env.local` de desarrollo |
| `NEXT_PUBLIC_FIREBASE_AUTH_DOMAIN` | idem |
| `NEXT_PUBLIC_FIREBASE_PROJECT_ID` | idem |
| `NEXT_PUBLIC_FIREBASE_STORAGE_BUCKET` | idem (columna inerte, sin uso) |
| `NEXT_PUBLIC_FIREBASE_MESSAGING_SENDER_ID` | idem |
| `NEXT_PUBLIC_FIREBASE_APP_ID` | idem |

**Configuración del proyecto en Vercel:**
```text
Framework Preset:  Next.js (detectado automáticamente)
Root Directory:    frontend
Install Command:   npm ci
Build Command:     npm run build
Output:            (por defecto de Next.js; no configurar)
```
> `Root Directory = frontend` es obligatorio: el `package.json` de Next.js está en esa
> carpeta y el repositorio no tiene `package.json` en la raíz. El repositorio no contiene
> `vercel.json`; toda la configuración es manual en el dashboard de Vercel.
> ⚠️ **Los `NEXT_PUBLIC_*` se hornean en tiempo de build.** Deben existir como
> variables de entorno **antes del primer build**; si se agregan después, hay que
> forzar un redeploy.

### 2.3 Seguridad de credenciales
- Ninguna credencial vive en el repo (verificado: cero `.env`/secrets trackeados;
  password de BD local solo en User Secrets).
- En Render las credenciales van **solo** en el dashboard (Environment del servicio).
- El password del service account de Firebase **nunca** se versiona ni se pega en docs.

---

## 3. Despliegue paso a paso

### Fase B — Provisionamiento (dashboard de Render)
1. **Crear la base de datos** (PostgreSQL) → anotar `DATABASE_URL`, host, usuario, nombre de BD.
2. **Crear servicio API:**
   - Environment: `ConnectionStrings__DefaultConnection` (convertido, ver §2.1),
     `Firebase__ServiceAccountJsonBase64`, `Cors__AllowedOrigins__0` (URL del
     frontend, ver §6).
   - Build Command: `dotnet publish Backend/Kiosco.API/Kiosco.API.csproj -c Release -o out`
   - Start Command: `dotnet out/Kiosco.API.dll --urls http://0.0.0.0:$PORT`
     (candidato verificado localmente — **confirmar compatibilidad con el runtime nativo
     de Render antes de usarlo, §9**).
   - ~~CORS pendiente~~ → **CORS implementado y probado** (§6).
3. **Crear proyecto frontend en Vercel:** Root Directory `frontend`, Install `npm ci`,
   Build `npm run build` (§2.2), env vars `NEXT_PUBLIC_*` **antes** del primer build.
4. **Consola de Firebase:** agregar el dominio `*.onrender.com` (API) **y el dominio de
   Vercel del frontend** (`*.vercel.app` o el dominio propio) a
   *Authentication → Settings → Authorized domains*. Si la API key tiene restricciones
   de referrer en Google Cloud Console, agregar esos dominios también.

### Fase C — Base de datos
4. *(Recomendado)* **Restore de prueba en una BD scratch** antes de tocar la definitiva.
5. **Restore definitivo** (§4).
6. **Verificaciones** (§5).

### Fase D — Verificación post-despliegue
7. Smoke E2E contra la URL de Render: login + Rubros + Productos + Proveedores + Cajas + informe.
8. Verificar en los logs de Render: consultas calificadas `kiosco_schema."..."` y
   `FROM "__EFMigrationsHistory"` sin esquema (lee de `public`).
9. Registrar el despliegue en `docs/AGENTS.md`.

---

## 4. Restauración del backup en Render (usuario NO superusuario)

### 4.1 Backup autorizado
`kiosco_db_kiosco_schema_20261122.dump` (formato custom `-Fc`, generado desde el estado
con `kiosco_schema`; incluye `CREATE SCHEMA kiosco_schema`, las 15 tablas con datos del
estado del 22/11/2026 (anteriores a M1/M2; ver la nota de actualización más abajo),
secuencias, índices, PKs, 17 FK y `public.__EFMigrationsHistory`).

> **Backup anterior** (`kiosco_db_backup_20261122.dump`, Fase 1): sus tablas están en
> `public` (se generó **antes** del movimiento). **No usar para Render** salvo que se
> le aplique después el script de 15 `ALTER TABLE ... SET SCHEMA`.
>
> ⚠️ **Actualizado 08/12/2026:** este dump es anterior a las migraciones
> `20261208004940_PagoProveedores`, `20261208194103_PagoHistoricos` (M1) y
> `20261208221713_AnulacionCompras` (M2), por lo que **no incluye** las tablas
> `PagoProveedores` / `PagoProveedorAplicaciones` ni las columnas `Anulada`,
> `FechaAnulacion` y `MotivoAnulacion` de `IngresosMercaderia`. Para desplegar el
> estado actual debe generarse un dump nuevo **con autorización expresa**; no se
> generó ni modificó ningún backup durante la formalización documental.
>
> **Para la actualización actual, usar el respaldo de `docs/PROCEDIMIENTO_PUBLICACION.md` §C**
> (dump nuevo de producción, verificado con hash). Este dump de 22/11/2026 solo sirve
> como referencia histórica de la restauración inicial.

### 4.2 Comando de restore
```powershell
pg_restore --host=<host>.render.com --port=5432 --username=<usuario_render> `
  --dbname=<nombre_bd> --no-owner --no-privileges --verbose "<ruta>\kiosco_db_kiosco_schema_20261122.dump"
```

| Bandera | Por qué es necesaria |
|---|---|
| `--no-owner` | **Obligatoria.** El dump graba a los objetos como propiedad de `postgres` (rol local). Sin la bandera, `pg_restore` emite `ALTER ... OWNER TO postgres` y **falla**: ese rol no existe en Render. Con ella, los objetos quedan dueños del usuario de Render (= owner de la base), que es quien puede crear `kiosco_schema` y gestionarlo |
| `--no-privileges` | La base no tiene GRANTs explícitos (`pg_default_acl` vacío); se incluye por seguridad ante cualquier ACL residual |

### 4.3 ⚠️ Precauciones para restaurar en una base VACÍA
1. **El usuario de Render debe ser owner de la base** (lo es por defecto): solo así puede
   ejecutar `CREATE SCHEMA kiosco_schema` y quedar como dueño de los objetos. Si fuera
   un usuario sin `CREATE` sobre la base, el restore fallaría en la primera línea.
2. **La base debe estar vacía** (sin objetos previos): si otro proyecto ya creó objetos
   en `public`, el restore igual funciona (todo lo nuestro entra a `kiosco_schema`), pero
   **`__EFMigrationsHistory` debe estar vacía o inexistente** — si existiera con otra
   migración ajena, verificar que no colisione (la nuestra es
   `20260913230009_InitialCreate`).
3. **No confundir base destino:** verificar siempre `SELECT current_database();` antes
   del restore. Nunca restaurar sobre `kiosco_db` local ni sobre `kiosco_db_test`.
4. **Compatibilidad de versión:** el dump se generó con **PostgreSQL 18.6** local. Antes
   de restaurar, confirmar la versión del servidor Render (`SELECT version();`). Si es
   **menor que 18**, el restore puede fallar por sintaxis nueva → probar primero en la
   BD scratch (paso 4 de la Fase C). Nuestro esquema usa solo tipos disponibles desde
   PG 10 (integer, varchar, numeric, boolean, timestamptz, identity), así que el riesgo
   es bajo, pero **debe probarse**.
5. **TLS:** la conexión a Render exige SSL. `pg_restore` lo hereda del `PGSSLMODE` o del
   parámetro; usar `PGSSLMODE=require` en la variable de entorno o la opción
   `--dbname` con la URI completa de Render (que ya trae `?sslmode=require`).
6. **No correr `dotnet ef database update` después del restore** si el restore ya
   trae `__EFMigrationsHistory` completa: EF verá la migración como aplicada. Correrlo
   solo si se creó la base desde cero **sin** restore (ahí sí aplica, y la migración
   creará `kiosco_schema` sola).
7. **Preservar el backup local:** no borrar; es el rollback. Verificar su SHA256 antes
   de cada uso.

---

## 5. Verificaciones (post-restore y post-despliegue)

```sql
-- 5.1 Estructura
SELECT table_schema, count(*) FROM information_schema.tables
 WHERE table_schema IN ('public','kiosco_schema') GROUP BY 1;
-- Esperado: kiosco_schema = 18 ; public = 1 (__EFMigrationsHistory) (verificado 08/12/2026)

-- 5.2 Historial EF en public
SELECT * FROM public."__EFMigrationsHistory";
-- Esperado (08/12/2026, 5 filas): 20260913230009_InitialCreate · 9.0.20;
-- 20261207214144_ProductoProveedorPrecioCompra · 9.0.23;
-- 20261208004940_PagoProveedores · 9.0.23;
-- 20261208194103_PagoHistoricos · 9.0.23 (M1, APLICADA en kiosco_db);
-- 20261208221713_AnulacionCompras · 9.0.23 (M2, APLICADA en kiosco_db)

-- 5.3 Integridad referencial (0 huérfanos esperados)
SELECT count(*) FROM kiosco_schema."DetallesVenta" d
  LEFT JOIN kiosco_schema."Ventas" v ON v."Id" = d."VentaId" WHERE v."Id" IS NULL;

-- 5.4 Conteos = baseline actualizado (verificación de lectura en kiosco_db, 08/12/2026)
-- Roles 3 · Permisos 18 · RolPermisos 38 · Usuarios 16 · Rubros 7 · Productos 24 ·
-- Stocks 24 · Proveedores 14 · Ventas 8 · DetallesVenta 8 · Cajas 7 ·
-- MovimientosCaja 12 · IngresosMercaderia 7 · DetallesIngresoMercaderia 8 ·
-- PagoProveedores 0 · PagoProveedorAplicaciones 0

-- 5.5 Índices (44 en kiosco_schema, verificado el 08/12/2026)
SELECT count(*) FROM pg_indexes WHERE schemaname = 'kiosco_schema';  -- 44
```

**Smoke funcional (E2E):** login admin → `GET /api/Rubros` (7) → `GET /api/Productos`
(11 activos) → `GET /api/Proveedores` → `GET /api/Cajas` (6) →
`GET/api/Informes/ventas` (200). Los endpoints devuelven solo `Activo = true`
(diseño de baja lógica).

> Los conteos de esta sección son los verificados el 08/12/2026. El módulo Clientes
> se eliminó el 09/12/2026: la migración `20261210013356_EliminarModuloClientes`
> reduce las tablas de 18 a 17 y elimina el permiso `clientes.gestionar`, pero
> **no fue aplicada a ninguna base de datos**; por eso los valores de arriba no
> fueron recalculados.

---

## 6. CORS — IMPLEMENTADO Y PROBADO (23/11/2026)

**Estado: ✅ implementado, compilado y probado.** Sin cambios pendientes de código por CORS.

### 6.1 Configuración actual
- **`Backend/Kiosco.API/Program.cs`** — la política `AllowFrontend` lee los orígenes
  desde la configuración (`Cors:AllowedOrigins`, array) y usa **`WithOrigins` con lista
  explícita (nunca `AllowAnyOrigin`)**. Fallback si no hay configuración:
  `["http://localhost:3000"]` (origen de desarrollo conservado).
- **`Backend/Kiosco.API/appsettings.json`** — `"Cors": { "AllowedOrigins": ["http://localhost:3000"] }`.

### 6.2 Variables de entorno (producción)
Configuración por índices, en el dashboard de Render:

| Variable | Ejemplo | Nota |
|---|---|---|
| `Cors__AllowedOrigins__0` | `https://<frontend>.onrender.com` | origen de producción |
| `Cors__AllowedOrigins__1` | `http://localhost:3000` | conservar desarrollo si se desea |

> ⚠️ Las variables de entorno de un array **reemplazan** la configuración del archivo:
> si seteás `__0`, el array queda solo con lo que declares (`__0`, `__1`, …). Para
> conservar `localhost:3000` en producción hay que declararlo explícitamente.

### 6.3 Pruebas realizadas (local, API publicada escuchando en `0.0.0.0:5099`)
| Prueba | Resultado |
|---|---|
| Origen permitido (`http://localhost:3000`, config appsettings) | ✅ header `Access-Control-Allow-Origin` presente |
| Orígenes no permitidos (`https://otro-origen.com`, `https://evil.example`) | ✅ **sin header** (bloqueado) |
| Preflight `OPTIONS` (con `Access-Control-Request-Method/Headers`) | ✅ **204** con `Allow-Methods`, `Allow-Headers: authorization` y `Allow-Origin` |
| Env vars `Cors__AllowedOrigins__0/1` (simulación Render) | ✅ `__0` (`https://mi-frontend.onrender.com`) y `__1` (`http://localhost:3000`) permitidos; `evil.example` bloqueado |
| Get con token contra endpoint protegido | ✅ 401 sin token + headers CORS correctos |

---

## 7. Riesgos conocidos

1. ~~**CORS hardcodeado**~~ → **RESUELTO (23/11/2026)**: configurable por configuración/env vars (§6).
2. **Versión de PostgreSQL** (medio-alto) — dump PG 18.6 → servidor Render menor;
   probar en scratch primero.
3. **Formato de connection string** (medio) — `postgres://` de Render ≠ formato Npgsql;
   requiere conversión + `SSL Mode=Require`.
4. **`Firebase__ServiceAccountJsonBase64` ausente** (medio) — crash al arrancar.
5. **Dominios de Firebase** (medio) — login falla si `*.onrender.com` no está en
   Authorized domains.
6. **`NEXT_PUBLIC_*` tardías** (medio) — se hornean en build; setear antes del primer build.
7. **`UseHttpsRedirection`** (bajo) — en Render el TLS termina en el proxy; loguea un
   warning y no redirige (funciona igual). Opcional desactivarlo en prod.
8. **Disco efímero** (bajo) — logs Serilog a archivo se pierden en redeploy.
9. **Compatibilidad de Render nativo con .NET 9 (SIN verificar — bloqueante para el
   despliegue):** comandos de build/start del runtime nativo de Render con .NET 9,
   SDK disponible en su entorno de build y manejo de `PORT`/start command — **ver §9**.
10. **Limitación de rollback de la migración `20261208194103_PagoHistoricos` (medio —
    conocida y aceptada):** la migración no puede revertirse mediante `Down()` una vez
    registrados pagos históricos. Estos pagos tienen `MovimientoCajaId = NULL`; el rollback
    intenta asignarles `0`, lo que viola la clave foránea y provoca el aborto de la
    transacción completa. PostgreSQL revierte la transacción sin dejar modificaciones
    parciales. **No se deben eliminar ni convertir pagos históricos para forzar un
    rollback.** Cualquier estrategia de reversión requiere una decisión explícita sobre la
    conservación de esos registros.
    **No implica que el `Up()` sea incorrecto:** la migración es aditiva, transaccional y no
    destructiva (sólo `DROP NOT NULL`, `ADD COLUMN Origen DEFAULT 0` y `ADD CONSTRAINT`).
    **Estado actual (08/12/2026):** M1 `20261208194103_PagoHistoricos` y M2
    `20261208221713_AnulacionCompras` están **aplicadas y verificadas en la base
    local `kiosco_db`** (historial EF con 5 filas). M2 es aditiva: agrega
    **columnas** `Anulada`, `FechaAnulacion` y `MotivoAnulacion` a
    `IngresosMercaderia`, no tablas nuevas. **No se afirma** que estén aplicadas
    en Render ni en ninguna otra base.

---

## 8. Checklist previo al despliegue

- [ ] Versión de PostgreSQL del servidor Render confirmada (≥ 16 ideal; si es < 18 → probar en scratch)
- [ ] Restore de prueba exitoso en BD scratch de Render
- [ ] Env vars de backend seteadas (connection string convertido + service account)
- [ ] **Compatibilidad Render nativo + .NET 9 verificada** (§9): build command, start command, SDK, `PORT`
- [ ] Start command con `--no-launch-profile --urls http://0.0.0.0:$PORT` (§2.1)
- [ ] Env vars de frontend seteadas **antes** del primer build
- [ ] `Cors__AllowedOrigins__0` (= URL del frontend) seteada en el servicio API (§6)
- [ ] Dominio `*.onrender.com` en Authorized domains de Firebase
- [x] ~~Cambio de CORS autorizado y compilado~~ → **hecho (23/11/2026), 295/295 en verde**
- [ ] Post-restore: 18 tablas en `kiosco_schema`, solo historial en `public`, conteos = baseline actualizado (§5.4); si se restaura el dump anterior a M1/M2, aplicar las migraciones pendientes (§4.1)
- [ ] Smoke E2E en verde contra la URL de Render
- [ ] Registro en `docs/AGENTS.md`

---

## 9. Método de despliegue: Render NATIVO (sin Docker) — requisitos POR VERIFICAR

**Decisión del responsable (23/11/2026): Docker queda descartado.** No se usará Docker
ni contenedores en este proyecto; el `Dockerfile` y `.dockerignore` creados durante la
preparación local fueron **eliminados del repositorio**. Todo lo documentado aquí asume
**Render nativo** (servicios con build/start commands, sin imagen).

**Hallazgo (verificado en https://render.com/docs/native-environments):** Render no
ofrece runtime nativo para .NET; su documentación indica Docker para ese caso. Como
Docker está descartado, **el mecanismo de ejecución del backend en Render no está
resuelto en esta documentación.** El repositorio no contiene `render.yaml` ni
configuración de Render: el mecanismo real del servicio existente se debe leer en el
dashboard (Runtime/Language, Build y Start Command, Auto-Deploy) y **no se debe cambiar**
sin autorización. El procedimiento está en `docs/PROCEDIMIENTO_PUBLICACION.md` §F.

**Estado: AÚN NO VERIFICADO EN RENDER.** Antes de desplegar hay que confirmar:

| Ítem a verificar | Por qué importa |
|---|---|
| Runtime/SDK de **.NET 9** disponible en el entorno de build de Render | El proyecto usa `net9.0`; si el SDK del entorno es menor, el build falla |
| **Build command** correcto para un servicio Web nativo con el repo en monorepo (`Backend/` contiene los `.csproj`) | Ejemplo candidato a verificar: `dotnet publish Backend/Kiosco.API/Kiosco.API.csproj -c Release -o ./out` — **no probado en Render** |
| **Start command** y expansión de `$PORT` | Verificado localmente (§2.1): `dotnet out/Kiosco.API.dll --urls http://0.0.0.0:$PORT` → Production + `0.0.0.0` — **pendiente de confirmar en Render** |
| Cómo asigna Render el `PORT` a los servicios nativos y si `ASPNETCORE_URLS` es alternativa soportada | Para no depender de la expansión de `$PORT` en el shell |
| Versiones/imágenes base de build que usa Render para .NET | Para anticipar incompatibilidades del SDK |

> **No se inventan comandos ni se afirma compatibilidad:** lo que figura en §2.1 es un
> **candidato verificado solo a nivel local** (publish + arranque de la DLL con
> `--urls http://0.0.0.0:$PORT` en Producción). La validación en Render es un paso
> previo obligatorio del aprovisionamiento (Fase B).
