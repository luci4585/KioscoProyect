# Procedimiento de actualización de producción — KioscoProyect

Estado: **NO EJECUTADO**. Este documento describe los pasos. Ninguna base de datos ni servicio externo fue modificado al prepararlo.

Reglas: no commit ni push hasta que el ensayo esté aprobado; no migrar producción sin respaldo verificado y diagnóstico limpio; no escribir contraseñas, cadenas de conexión ni tokens en archivos del repositorio.

---

## A. Inventario de Git

Rama: `master` · remoto: `origin` (GitHub). Revisar con `git status` antes de agregar.

**Incluir** (agregar por nombre, nunca `git add .`):

- Backend modificado y nuevo: `Backend/` (sin `bin/`, `obj/`, `logs/`), incluidas las migraciones nuevas `20261210013356_EliminarModuloClientes`, `20261210104407_ProteccionesIntegridad`, `20261210150608_IntegridadHistorialReversion` (`.cs` y `.Designer.cs`).
- Eliminaciones del módulo Clientes (archivos ya eliminados en el árbol de trabajo; agregar con `git add -u <ruta>`).
- Frontend modificado y nuevo: `frontend/src/`, `frontend/package.json`, `frontend/package-lock.json`, configuración de Next.js y TypeScript.
- Documentación: `docs/DESPLIEGUE_RENDER.md`, `docs/PROCEDIMIENTO_PUBLICACION.md`, `docs/migraciones_pendientes.sql`, `docs/diagnostico_produccion_SOLO_LECTURA.sql`.

**Revisar antes de incluir** (modificados, no revisados en esta preparación): `docs/AGENTS.md`, `docs/RoadMap.md`, `docs/SDD_Sistema_Gestion_Kiosco.md`.

**Excluir:**

- `frontend/.env.local` y cualquier `.env*` (ignorado por `.gitignore`; contiene variables locales).
- `node_modules/`, `frontend/.next/`, `out/`, `bin/`, `obj/`, `Backend/**/logs/`.
- `graphify-out/` (artefacto generado).
- `scripts/` (sin seguimiento): `seed-kiosco.mjs` e `INVENTARIO_INICIAL.md` son datos de desarrollo.
- Archivos temporales en el escritorio de scratchpad (fuera del repositorio).

Antes de cualquier commit, comprobar que no haya secretos:

```powershell
git diff --cached --name-only | Select-String -Pattern "\.env|secret|credential|\.pem|\.dump"
```

Debe devolver nada.

---

## B. Variables a revisar (sin valores)

Nunca copiar los valores a este repositorio.

**Render — servicio existente del backend** (revisar en el dashboard; confirmar que existan con esos nombres):

| Variable | Qué debe contener | Notas |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | Swagger solo en Development. |
| `ConnectionStrings__DefaultConnection` | Cadena Npgsql de la base de producción | Debe incluir `SSL Mode=Require`. No cambiar sin autorización. |
| `Firebase__ServiceAccountJsonBase64` | Base64 del JSON de cuenta de servicio | El programa no arranca si falta. |
| `Cors__AllowedOrigins__0` | Origen de Vercel en producción (`https://...`) | Si se define `__0`, declarar `__1` para conservar cualquier otro origen necesario. |
| `CuentaCorriente__FechaInicioSeguimiento` | No definida | Verificado: producción usa `appsettings.json` (`""`). No crear la variable sin decisión explícita. |

**Vercel — proyecto frontend** (Root Directory `frontend`, Install `npm ci`, Build `npm run build`, Framework Next.js):

| Variable | Qué debe contener |
|---|---|
| `NEXT_PUBLIC_API_URL` | URL pública del backend en Render, sin `/api` ni barra final. Si falta, el código usa `http://localhost:5009` y el frontend queda roto. |
| `NEXT_PUBLIC_FIREBASE_API_KEY` | Desde la consola de Firebase. |
| `NEXT_PUBLIC_FIREBASE_AUTH_DOMAIN` | Desde la consola de Firebase. |
| `NEXT_PUBLIC_FIREBASE_PROJECT_ID` | Desde la consola de Firebase. |
| `NEXT_PUBLIC_FIREBASE_STORAGE_BUCKET` | Desde la consola de Firebase. |
| `NEXT_PUBLIC_FIREBASE_MESSAGING_SENDER_ID` | Desde la consola de Firebase. |
| `NEXT_PUBLIC_FIREBASE_APP_ID` | Desde la consola de Firebase. |

Estas variables `NEXT_PUBLIC_*` se incorporan en el build: si se cambian, hay que volver a desplegar el frontend.

---

## C. Respaldo de PostgreSQL (producción)

Ejecutar desde PowerShell. La cadena de conexión va en una variable de entorno de la sesión, nunca en un archivo.

```powershell
$env:KIOSCO_PROD_URL = "<cadena de conexión de Render, copiada del dashboard>"
$fecha = Get-Date -Format "yyyyMMdd_HHmm"
$destino = "C:\Respaldos\kiosco_prod_$fecha.dump"
New-Item -ItemType Directory -Force -Path "C:\Respaldos" | Out-Null
pg_dump --format=custom --no-owner --no-privileges --file="$destino" "$env:KIOSCO_PROD_URL"
Remove-Item Env:KIOSCO_PROD_URL
```

Verificar que el respaldo es legible y calcular su hash:

```powershell
pg_restore --list "$destino" | Select-Object -First 5
Get-FileHash "$destino" -Algorithm SHA256
```

Guardar el hash fuera del repositorio. Sin un respaldo verificado no se continúa.

---

## D. Ensayo en base descartable (PostgreSQL local)

Requisitos: PostgreSQL local con `psql` y `pg_restore` en el PATH. Hoy no están en el PATH (el servicio `postgresql-x64-18` sí está activo).

Crear la base de ensayo. Nombre fijo, distinto de `kiosco_db`, `kiosco_db_test` y de la base de producción:

```powershell
$env:PGPASSWORD = "<contraseña del usuario local, solo en esta sesión>"
psql -h localhost -p 5432 -U postgres -c "CREATE DATABASE kiosco_scratch_ensayo;"
```

Restaurar el respaldo en la base de ensayo:

```powershell
pg_restore --no-owner --no-privileges --exit-on-error -h localhost -p 5432 -U postgres -d kiosco_scratch_ensayo "C:\Respaldos\kiosco_prod_<fecha>.dump"
```

**Verificar identidad antes de aplicar nada:**

```powershell
psql -h localhost -U postgres -d kiosco_scratch_ensayo -tAc "SELECT current_database();"
```

Debe devolver exactamente `kiosco_scratch_ensayo`. Si no, detenerse.

Aplicar el SQL definitivo con parada en el primer error:

```powershell
psql -h localhost -U postgres -d kiosco_scratch_ensayo -v ON_ERROR_STOP=1 -f "C:\Users\Oasis Desktop\source\repos\KioscoProyect\docs\migraciones_pendientes.sql"
```

Resultado esperado: termina en `COMMIT` sin errores. Cualquier error debe quedar registrado y no se continúa.

Verificaciones posteriores en el ensayo:

```powershell
psql -h localhost -U postgres -d kiosco_scratch_ensayo -c "SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY 1;"
psql -h localhost -U postgres -d kiosco_scratch_ensayo -c "SELECT to_regclass('kiosco_schema.\"MovimientosStock\"');"
```

Comparar conteos de tablas históricas (`Ventas`, `DetallesVenta`, `IngresosMercaderia`, `DetallesIngresoMercaderia`, `PagoProveedores`, `Stocks`) entre el respaldo restaurado y el ensayo tras migrar: deben coincidir.

Para repetir el ensayo, eliminar **solo** la base de ensayo: `DROP DATABASE kiosco_scratch_ensayo;` (verificar el nombre antes).

---

## E. Aplicar a producción

**Secuencia obligatoria con Auto-Deploy (verificado: Render y Vercel despliegan cada push a `master`):**

1. Un push desplegaría el backend nuevo (Render, ~1 min) y el frontend (Vercel) **antes** de que existan las tablas y columnas nuevas. Por eso no se hace push hasta cerrar esta secuencia.
2. Opción A (recomendada): en Render, `KioscoProyect` → Settings → Auto-Deploy → desactivar; en Vercel, desactivar el despliegue automático de producción o cambiar temporalmente la rama de producción. Son cambios de configuración: requieren autorización explícita.
3. Aplicar migraciones (este §E), verificar, y solo entonces hacer push o Manual Deploy en Render.
4. Reactivar Auto-Deploy `On Commit` después de verificar el despliegue.

**Plan de expiración:** la base `kiosco-db` (plan Free) figura para expirar el **24/12/2026** y se borrará salvo que se actualice a un plan de pago. Es una decisión de facturación del responsable, no se cambia desde aquí.

Condiciones obligatorias, todas:

1. Respaldo de C verificado con hash guardado.
2. Ensayo de D aprobado sin errores.
3. Diagnóstico `docs/diagnostico_produccion_SOLO_LECTURA.sql` ejecutado en producción con todos los controles en cero (o cada hallazgo resuelto por decisión explícita).
4. Autorización explícita del responsable.

Orden:

1. Ejecutar el diagnóstico (solo lectura) y guardar la salida.
2. Ejecutar el respaldo de C.
3. Aplicar el SQL con la misma línea de D, usando la URL de producción en una variable de sesión:

```powershell
$env:KIOSCO_PROD_URL = "<cadena de conexión de producción>"
psql "$env:KIOSCO_PROD_URL" -v ON_ERROR_STOP=1 -f "C:\Users\Oasis Desktop\source\repos\KioscoProyect\docs\migraciones_pendientes.sql"
Remove-Item Env:KIOSCO_PROD_URL
```

4. Verificar `__EFMigrationsHistory` (deben aparecer las tres migraciones) y los conteos de tablas históricas.

Si la guarda de `MovimientosStock` aborta, la transacción se revierte completa: no queda nada aplicado. Ver §I.

---

## F. Desplegar el backend en Render (servicio existente)

**Verificado en el dashboard (10/12/2026)** — servicio `KioscoProyect` (Web Service, plan Free, región Oregon):

- Repositorio `luci4585/KioscoProyect`, rama `master`, **Root Directory `Backend/`**.
- Build: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 9.0 --install-dir "$PWD/.dotnet" && "$PWD/.dotnet/dotnet" publish Kiosco.API/Kiosco.API.csproj -c Release -o out`
- Start: `"$PWD/.dotnet/dotnet" out/Kiosco.API.dll --urls http://0.0.0.0:${PORT:-10000}`
- Pre-Deploy: vacío.
- **Auto-Deploy: `On Commit`** — cada push a `master` despliega el backend solo. Ver §E.
- Último despliegue exitoso: commit `8ade793`, Auto-Deploy. URL pública `https://kioscoproyect.onrender.com` (responde `401` a `GET /api/Rubros` sin token).
- Variables (solo nombres): `ASPNETCORE_ENVIRONMENT`, `ConnectionStrings__DefaultConnection`, `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, `Firebase__ServiceAccountJsonBase64`. **`CuentaCorriente__FechaInicioSeguimiento` NO está definida**: producción usa `appsettings.json` (`""`).

Nota: el repositorio no contiene `render.yaml` ni `Dockerfile`; la configuración vive en el dashboard.

Antes de desplegar, registrar en el dashboard del servicio existente:

- Runtime / Language.
- Build Command y Start Command actuales.
- Auto-Deploy (activado o no).
- Nombres de las variables de entorno (sin valores).

Solo entonces se decide el procedimiento. **No cambiar la configuración del servicio** sin autorización. **No crear servicios nuevos.**

Verificación tras el despliegue:

```powershell
curl.exe -s -o NUL -w "%{http_code}`n" "https://<servicio>.onrender.com/api/Rubros"
```

Resultado esperado: `401` sin token. Revisar los logs del servicio en Render: no debe aparecer `Failed to determine the https port for redirect` como error, solo como advertencia (no hay redirección HTTPS en Render).

---

## G. Desplegar el frontend en Vercel

1. Proyecto Vercel: Root Directory `frontend`, Framework Next.js, Install `npm ci`, Build `npm run build`.
2. Definir las variables de la tabla B antes del primer despliegue.
3. Desplegar y verificar que el bundle no contenga `localhost:5009`: en la copia local con el mismo `NEXT_PUBLIC_API_URL`, `Select-String -Path frontend\.next\static\*.js -Pattern "localhost:5009"` debe devolver nada.

---

## H. Firebase, CORS, autenticación y verificación final

Firebase (consola, sin valores inventados):

- Authentication → Settings → Authorized domains: agregar el dominio de Render del backend si el frontend lo requiere, y el dominio de Vercel de producción.
- Si la clave de API tiene restricciones de referrer en Google Cloud, agregar también el dominio de Vercel.

CORS: `Cors:AllowedOrigins` debe contener exactamente el origen de Vercel (esquema y dominio, sin barra final). Un origen no listado no recibe cabecera CORS.

Verificación funcional en producción:

1. Login con un usuario existente (Firebase).
2. Rubros, Productos, Proveedores (listado y CUIT), Cajas (apertura/cierre), Informes.
3. Venta de prueba **solo** si el responsable lo autoriza expresamente (escribe datos en producción).
4. Confirmar que el módulo Clientes no aparece en el menú y que `clientes.gestionar` no concede acceso.

---

## I. Fallos y rollback

**Antes del `COMMIT`:** el archivo `migraciones_pendientes.sql` es una sola transacción. Si falla cualquier paso, incluida la guarda, PostgreSQL revierte todo. Con `ON_ERROR_STOP=1` psql se detiene y cierra la sesión, lo que también revierte.

**Después del `COMMIT`:** no hay rollback automático. Las opciones reales son:

1. Restaurar el respaldo de C en una base nueva y cambiar la conexión del backend solo con autorización. Se pierden las escrituras posteriores al respaldo.
2. No usar los métodos `Down()` de EF. `IntegridadHistorialReversion.Down()` elimina la tabla `MovimientosStock` y `ProteccionesIntegridad.Down()` elimina columnas con datos. Son destructivos y no son un rollback válido.

Si el backend nuevo falla con el esquema anterior, la vía es la misma: el backend anterior no funciona con el esquema migrado, así que la restauración de C es el único camino.

Si el frontend falla, Vercel permite volver a un despliegue anterior sin tocar la base de datos.
